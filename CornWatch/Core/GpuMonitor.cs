using System.Diagnostics;
using CornWatch.Models;

namespace CornWatch.Core;

/// <summary>
/// Reads load, VRAM and vendor sensors for every hardware GPU, largest VRAM first.
/// Adapters (name, VRAM size, LUID) come from DXGI; load comes from the
/// "GPU Engine" perf category, which has one instance per process per engine.
/// The whole category is re-read every tick so processes that start or exit
/// after launch are counted correctly. The adapter list is re-checked every 30 s:
/// a driver update or an eGPU replug gives an adapter a new LUID, and without the
/// re-check its load and VRAM would read 0 until CornWatch restarted.
/// </summary>
internal sealed class GpuMonitor : IDisposable
{
    private const StringComparison IgnoreCase = StringComparison.OrdinalIgnoreCase;
    private const string EngineCategory = "GPU Engine", EngineCounter = "Utilization Percentage";
    private const string MemoryCategory = "GPU Adapter Memory", MemoryCounter = "Dedicated Usage";

    private sealed record GpuSlot(DxgiAdapter Adapter, PerformanceCounter? VramUsed, object? SensorDevice);

    private const long AdapterRecheckMs = 30_000;

    private readonly HardwareSensors _sensors;
    private List<GpuSlot> _slots = [];
    private Dictionary<string, CounterSample> _prevSamples = new(StringComparer.OrdinalIgnoreCase);
    private readonly RetryGate _engineGate = new();
    private bool _disposed;
    private long _nextAdapterCheck;
    private string _adapterSummary = string.Empty;
    private volatile string _debugSensorDump = string.Empty;

    // Read from the UI thread (GPU / Sensor Debug); rebuilt on the poll thread every tick.
    public string DebugSensorDump => _debugSensorDump;

    public GpuMonitor(HardwareSensors sensors)
    {
        this._sensors = sensors;
        BuildSlots(DxgiAdapters.Enumerate());
    }

    private void BuildSlots(List<DxgiAdapter> adapters)
    {
        var devices = _sensors.MatchGpus([.. adapters.Select(a => a.Name)]);
        var memoryInstances = InstanceNames(MemoryCategory);
        var slots = new List<GpuSlot>(adapters.Count);
        for (var i = 0; i < adapters.Count; i++)
            slots.Add(new GpuSlot(adapters[i], CreateVramCounter(memoryInstances, adapters[i].LuidTag), devices[i]));

        var old = _slots;
        _slots = slots;
        foreach (var slot in old) slot.VramUsed?.Dispose();
        _prevSamples.Clear();
        _nextAdapterCheck = Environment.TickCount64 + AdapterRecheckMs;

        _adapterSummary = slots.Count == 0
            ? "No hardware GPU adapters found via DXGI."
            : "Adapters (DXGI):\n" + string.Join("\n", slots.Select(s =>
                $"  {s.Adapter.Name}  VRAM={s.Adapter.DedicatedBytes / 1048576f:0} MB  {s.Adapter.LuidTag}  " +
                $"vram-counter={(s.VramUsed is null ? "no" : "ok")}  sensors={(s.SensorDevice is null ? "no" : "ok")}"));
        RefreshSensorDump();
        SessionLog.Write("[GPU] " + _debugSensorDump.Replace("\n", " | "));
    }

    private void RefreshSensorDump() => _debugSensorDump = _adapterSummary + "\n" + _sensors.Describe();

    // Every 30 s: if the set of adapter LUIDs changed (driver update, GPU reset, eGPU plugged or
    // unplugged), rebuild the slots and their counters.
    private void RecheckAdapters()
    {
        var now = Environment.TickCount64;
        if (now < _nextAdapterCheck) return;
        _nextAdapterCheck = now + AdapterRecheckMs;

        var adapters = DxgiAdapters.Enumerate();
        // An empty list is a failed enumeration (every PC has a display adapter): keep what we have.
        if (adapters.Count == 0) return;
        if (SameLuids(adapters.Select(a => a.LuidTag), _slots.Select(s => s.Adapter.LuidTag))) return;
        SessionLog.Write($"[GPU] adapters changed ({_slots.Count} → {adapters.Count}); re-reading them");
        BuildSlots(adapters);
    }

    internal static bool SameLuids(IEnumerable<string> a, IEnumerable<string> b) =>
        new HashSet<string>(a, StringComparer.OrdinalIgnoreCase).SetEquals(b);

    public List<GpuInfo> Read()
    {
        if (_disposed) return [];
        try { RecheckAdapters(); }
        catch (Exception ex) { SessionLog.Write("GPU_RECHECK", ex); }
        try { RefreshSensorDump(); }
        catch (Exception ex) { SessionLog.Write("GPU_SENSOR_DUMP", ex); }

        var loads = ReadEngineLoads();
        var result = new List<GpuInfo>(_slots.Count);
        foreach (var slot in _slots)
        {
            var reading = _sensors.ReadGpu(slot.SensorDevice);
            var info = new GpuInfo
            {
                Name = slot.Adapter.Name,
                VramTotalMb = slot.Adapter.DedicatedBytes / 1048576f,
                TemperatureCelsius = reading.TemperatureCelsius,
                FanRpm = reading.FanRpm,
                PowerWatts = reading.PowerWatts,
            };
            if (loads.TryGetValue(slot.Adapter.LuidTag, out var load))
            {
                info.UsagePercent = Math.Clamp(load.threeD, 0f, 100f);
                info.ComputeUsagePercent = Math.Clamp(load.compute, 0f, 100f);
            }
            if (slot.VramUsed is not null)
                try { info.VramUsedMb = slot.VramUsed.NextValue() / 1048576f; }
                catch (Exception ex) { SessionLog.Write("GPU_READ_VRAM", ex); }
            if (info.VramTotalMb > 0)
                info.VramUsagePercent = Math.Min(100f, info.VramUsedMb / info.VramTotalMb * 100f);
            result.Add(info);
        }
        return result;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var slot in _slots) slot.VramUsed?.Dispose();
    }

    // Per adapter (keyed by LUID tag): load of its busiest 3D / Compute engine, like Task Manager.
    // Each engine's load is the sum over the processes using it; summing across engines as well
    // over-reported GPUs with several 3D engines (two engines at 50% showed as 100%).
    private Dictionary<string, (float threeD, float compute)> ReadEngineLoads()
    {
        var loads = new Dictionary<string, (float threeD, float compute)>(StringComparer.OrdinalIgnoreCase);
        if (_slots.Count == 0 || !_engineGate.IsOpen(Environment.TickCount64)) return loads;
        var perEngine = new Dictionary<string, (string tag, bool is3D, float load)>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var instances = new PerformanceCounterCategory(EngineCategory).ReadCategory()[EngineCounter];
            if (instances is null) return loads;

            var samples = new Dictionary<string, CounterSample>(StringComparer.OrdinalIgnoreCase);
            foreach (InstanceData inst in instances.Values)
            {
                var name = inst.InstanceName;
                var is3D = name.Contains("engtype_3D", IgnoreCase);
                if (!is3D && !name.Contains("engtype_Compute", IgnoreCase)) continue;
                if (LuidTagOf(name) is not { } tag || EngineKeyOf(name) is not { } engine) continue;

                samples[name] = inst.Sample;
                if (!_prevSamples.TryGetValue(name, out var prev)) continue;
                var value = CounterSample.Calculate(prev, inst.Sample);
                if (!float.IsFinite(value)) continue;

                var sum = perEngine.TryGetValue(engine, out var e) ? e.load : 0f;
                perEngine[engine] = (tag, is3D, sum + value);
            }
            _prevSamples = samples;
            _engineGate.Succeeded();

            foreach (var (tag, is3D, load) in perEngine.Values)
            {
                var cur = loads.GetValueOrDefault(tag);
                loads[tag] = is3D ? (Math.Max(cur.threeD, load), cur.compute) : (cur.threeD, Math.Max(cur.compute, load));
            }
        }
        catch (Exception ex)
        {
            // A one-off failure (driver restarting) or a missing category (very old Windows / no
            // WDDM 2.x driver) — try again later, but not every tick.
            _engineGate.Failed(Environment.TickCount64);
            _prevSamples.Clear();
            SessionLog.Write("GPU_READ_ENGINES", ex);
        }
        return loads;
    }

    // "pid_1234_luid_0x00000000_0x00014A30_phys_0_eng_0_engtype_3D" → "luid_0x00000000_0x00014A30"
    internal static string? LuidTagOf(string instanceName)
    {
        const int tagLength = 26;
        var start = instanceName.IndexOf("luid_0x", IgnoreCase);
        return start < 0 || start + tagLength > instanceName.Length ? null : instanceName.Substring(start, tagLength);
    }

    // "pid_1234_luid_0x00000000_0x00014A30_phys_0_eng_3_engtype_3D" → "luid_0x00000000_0x00014A30_phys_0_eng_3"
    // (one physical engine, shared by every process that uses it).
    internal static string? EngineKeyOf(string instanceName)
    {
        var start = instanceName.IndexOf("luid_0x", IgnoreCase);
        var end = instanceName.IndexOf("_engtype_", IgnoreCase);
        return start < 0 || end <= start ? null : instanceName[start..end];
    }

    private static string[] InstanceNames(string category)
    {
        try { return new PerformanceCounterCategory(category).GetInstanceNames(); }
        catch (Exception ex)
        {
            SessionLog.Write($"GPU_INSTANCES {category}", ex);
            return [];
        }
    }

    private static PerformanceCounter? CreateVramCounter(string[] instances, string luidTag)
    {
        try
        {
            var instance = instances.FirstOrDefault(n => n.Contains(luidTag, IgnoreCase));
            return instance is null ? null : new PerformanceCounter(MemoryCategory, MemoryCounter, instance);
        }
        catch (Exception ex)
        {
            SessionLog.Write("GPU_VRAM_COUNTER", ex);
            return null;
        }
    }
}
