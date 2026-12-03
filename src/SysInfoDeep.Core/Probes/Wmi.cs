using System.Management;

namespace SysInfoDeep.Core.Probes;

/// <summary>
/// Minimal WMI reader with a hard timeout. WMI is the least trustworthy level
/// (ARCHITECTURE.md trust level 5); on a live USB or a broken WMI store it can hang,
/// so every query is bounded and failures degrade to an empty result (FR-019).
/// </summary>
public static class Wmi
{
    public static IReadOnlyList<IReadOnlyDictionary<string, string>> Query(string wql, int timeoutMs = 6000)
    {
        try
        {
            var task = Task.Run(() => QueryCore(wql));
            if (!task.Wait(timeoutMs))
            {
                return Array.Empty<IReadOnlyDictionary<string, string>>();
            }

            return task.Result;
        }
        catch (Exception)
        {
            return Array.Empty<IReadOnlyDictionary<string, string>>();
        }
    }

    public static IReadOnlyDictionary<string, string>? QueryFirst(string wql, int timeoutMs = 6000) =>
        Query(wql, timeoutMs).FirstOrDefault();

    private static IReadOnlyList<IReadOnlyDictionary<string, string>> QueryCore(string wql)
    {
        var rows = new List<IReadOnlyDictionary<string, string>>();
        using var searcher = new ManagementObjectSearcher(wql);
        using var collection = searcher.Get();

        foreach (ManagementBaseObject item in collection)
        {
            var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (PropertyData property in item.Properties)
            {
                row[property.Name] = Format(property.Value);
            }

            rows.Add(row);
        }

        return rows;
    }

    private static string Format(object? value) => value switch
    {
        null => string.Empty,
        string s => s.Trim(),
        string[] array => string.Join(", ", array),
        _ => value.ToString()?.Trim() ?? string.Empty,
    };
}
