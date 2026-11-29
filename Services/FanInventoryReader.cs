using LibreHardwareMonitor.Hardware;

namespace XinSpect;

public sealed record FanChannelReading(string Identifier, string Device, string Sensor, double? Rpm, string? Error = null);
public sealed record FanInventory(IReadOnlyList<FanChannelReading> Channels, IReadOnlyList<string> Errors);

/// <summary>Read all exposed tachometer channels recursively, including stopped and unread channels.</summary>
public static class FanInventoryReader
{
    public static FanInventory Read(IEnumerable<IHardware> hardware) => ReadTree(hardware,
        h => h.SubHardware, h => h.Name, h => h.Update(),
        h => h.Sensors.Where(s => s.SensorType == SensorType.Fan)
            .Select(s => new FanChannelReading(s.Identifier.ToString(), "", s.Name, s.Value)));

    // The production adapter and regression fixtures exercise the same traversal and projection.
    internal static FanInventory ReadTree<T>(IEnumerable<T> roots, Func<T, IEnumerable<T>> children,
        Func<T, string> name, Action<T> update, Func<T, IEnumerable<FanChannelReading>> read) where T : class
    {
        var rows = new List<FanChannelReading>();
        var errors = new List<string>();
        var seen = new HashSet<T>(ReferenceEqualityComparer.Instance);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        void Visit(T node, string parent, int depth)
        {
            if (!seen.Add(node)) return;
            if (depth > 32 || seen.Count > 4096) { errors.Add("Hardware tree limit reached"); return; }
            string path = parent;
            try { path = parent.Length == 0 ? name(node) : parent + " / " + name(node); }
            catch (Exception ex) { errors.Add("Hardware name: " + ex.GetType().Name); }
            string? updateError = null;
            try { update(node); }
            catch (Exception ex) { updateError = ex.GetType().Name; errors.Add(path + ": " + updateError); }
            try
            {
                foreach (var channel in read(node))
                {
                    if (!string.IsNullOrEmpty(channel.Identifier) && !ids.Add(channel.Identifier)) continue;
                    double? value = channel.Rpm is double rpm && double.IsFinite(rpm) && rpm >= 0 ? rpm : null;
                    rows.Add(channel with { Device = path, Rpm = updateError is null ? value : null, Error = updateError ?? channel.Error });
                }
            }
            catch (Exception ex) { errors.Add(path + ": " + ex.GetType().Name); }
            try { foreach (T child in children(node)) Visit(child, path, depth + 1); }
            catch (Exception ex) { errors.Add(path + ": " + ex.GetType().Name); }
        }
        foreach (T root in roots) Visit(root, "", 0);
        return new(rows, errors);
    }
}
