using Microsoft.Win32;

namespace SysInfoDeep.Core.Probes;

/// <summary>Small registry helpers with the same "never throw" policy as <see cref="Wmi"/>.</summary>
public static class RegistryProbe
{
    public static string ReadString(RegistryHive hive, string subKey, string valueName)
    {
        try
        {
            using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Default);
            using var key = root.OpenSubKey(subKey, writable: false);
            return key?.GetValue(valueName)?.ToString()?.Trim() ?? string.Empty;
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    public static string ReadLocalMachineString(string subKey, string valueName) =>
        ReadString(RegistryHive.LocalMachine, subKey, valueName);

    public static IReadOnlyDictionary<string, string> ReadLocalMachineValues(string subKey)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
            using var key = root.OpenSubKey(subKey, writable: false);
            if (key is null)
            {
                return values;
            }

            foreach (var name in key.GetValueNames())
            {
                var value = key.GetValue(name);
                if (value is not null)
                {
                    values[name] = value.ToString()?.Trim() ?? string.Empty;
                }
            }
        }
        catch (Exception)
        {
            // Registry level is optional; a missing key is not an error.
        }

        return values;
    }
}
