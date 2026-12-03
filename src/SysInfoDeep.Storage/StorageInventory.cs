using SysInfoDeep.Core.Storage;

namespace SysInfoDeep.Storage;

/// <summary>
/// Builds the disk list from FlashTester (it already knows volumes, protection and USB link)
/// and enriches it with our own IOCTL passport (FR-009).
/// </summary>
public static class StorageInventory
{
    public static async Task<(IReadOnlyList<DiskInfo> Disks, string Source, string? Error)> ReadAsync(
        FlashTesterClient? flashTester,
        WindowsDiskInspector inspector,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<DiskInfo> disks = Array.Empty<DiskInfo>();
        string source = "IOCTL (Windows)";
        string? error = null;

        if (flashTester is not null)
        {
            var run = await flashTester.RunAsync(new[] { "list", "--json" }, TimeSpan.FromSeconds(45), cancellationToken)
                .ConfigureAwait(false);

            if (!run.TimedOut && run.ExitCode == 0)
            {
                var parsed = FlashTesterJson.ParseDiskList(run.StandardOutput, out string parseError);
                if (parsed is not null)
                {
                    disks = MapDisks(parsed);
                    source = "FlashTester " + flashTester.Binary.Version;
                }
                else
                {
                    error = parseError;
                }
            }
            else
            {
                error = run.TimedOut
                    ? "FlashTester list не ответил за 45 секунд."
                    : $"FlashTester list завершился с кодом {run.ExitCode}: {FirstLine(run.StandardError)}";
            }
        }
        else
        {
            error = "FlashTester недоступен.";
        }

        if (disks.Count == 0)
        {
            disks = inspector.Enumerate();
            source = "IOCTL (Windows)";
        }

        if (disks.Count > 0)
        {
            disks = inspector.Enrich(disks);
        }

        return (disks, source, error);
    }

    public static IReadOnlyList<DiskInfo> MapDisks(IReadOnlyList<FlashTesterDisk> entries, string? systemDrive = null)
    {
        string drive = (systemDrive ?? Environment.GetEnvironmentVariable("SystemDrive") ?? "C:").TrimEnd('\\', '/').ToUpperInvariant() + "\\";
        var disks = new List<DiskInfo>(entries.Count);

        foreach (var entry in entries)
        {
            if (!int.TryParse(entry.Id, out int number))
            {
                continue;
            }

            var mountPoints = entry.Volumes?
                .SelectMany(v => v.MountPoints ?? new List<string>())
                .Where(m => !string.IsNullOrWhiteSpace(m))
                .Select(m => m.Trim())
                .ToList() ?? new List<string>();

            bool holdsSystem = mountPoints.Any(m => string.Equals(m, drive, StringComparison.OrdinalIgnoreCase));
            bool protectedSystem = entry.Protected?.Contains("system disk", StringComparison.OrdinalIgnoreCase) == true;
            bool protectedOther = !string.IsNullOrWhiteSpace(entry.Protected) && !protectedSystem;

            string model = string.Join(" ", new[] { entry.Vendor, entry.Product }.Where(s => !string.IsNullOrWhiteSpace(s))).Trim();
            if (model.Length == 0)
            {
                model = "диск без имени";
            }

            disks.Add(new DiskInfo
            {
                Number = number,
                Model = model,
                Serial = entry.Serial?.Trim() ?? string.Empty,
                Firmware = entry.Revision?.Trim() ?? string.Empty,
                Bus = entry.Bus?.Trim() ?? string.Empty,
                SizeBytes = entry.Size,
                IsSystemDisk = holdsSystem || protectedSystem,
                Protection = entry.Protected?.Trim() ?? string.Empty,
                Volumes = mountPoints,
                Removable = entry.Removable,
                SsdHint = entry.SsdHint,
                UsbLink = entry.Usb?.Link ?? string.Empty,
                PlaceholderSerial = IsPlaceholder(entry.PlaceholderSerial),
                Limited = protectedOther,
            });
        }

        // A volume visible on two physical disks is a Storage Space, a dynamic disk or a
        // RAID member; the per-disk volume list is only approximate then.
        var sharedVolumes = disks
            .SelectMany(disk => disk.Volumes.Select(volume => (disk.Number, Volume: volume)))
            .GroupBy(item => item.Volume, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Select(item => item.Number).Distinct().Count() > 1)
            .Select(group => group.Key)
            .ToList();

        if (sharedVolumes.Count > 0)
        {
            for (int i = 0; i < disks.Count; i++)
            {
                var shared = disks[i].Volumes
                    .Where(volume => sharedVolumes.Contains(volume, StringComparer.OrdinalIgnoreCase))
                    .ToList();
                if (shared.Count == 0)
                {
                    continue;
                }

                string note = $"Том {string.Join(", ", shared)} виден на нескольких дисках (Storage Space или RAID): принадлежность томов приблизительна.";
                disks[i] = disks[i] with
                {
                    Limited = true,
                    Limitations = disks[i].Limitations.Append(note).ToArray(),
                };
            }
        }

        return disks;
    }

    private static bool IsPlaceholder(System.Text.Json.JsonElement? element)
    {
        if (element is null)
        {
            return false;
        }

        return element.Value.ValueKind switch
        {
            System.Text.Json.JsonValueKind.True => true,
            System.Text.Json.JsonValueKind.String => !string.IsNullOrWhiteSpace(element.Value.GetString()),
            System.Text.Json.JsonValueKind.Number => element.Value.GetInt32() != 0,
            _ => false,
        };
    }

    private static string FirstLine(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "без сообщения";
        }

        return text.Split('\n')[0].Trim();
    }
}
