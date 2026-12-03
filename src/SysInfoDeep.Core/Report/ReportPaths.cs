namespace SysInfoDeep.Core.Report;

/// <summary>Where the report files go and whether a fallback location was used (FR-024, EC-006).</summary>
public sealed record ReportTarget
{
    public required string Directory { get; init; }
    public required string BaseName { get; init; }
    public required bool AlsoJson { get; init; }
    public bool FallbackUsed { get; init; }
    public string FallbackReason { get; init; } = string.Empty;

    public string MarkdownPath => Path.Combine(Directory, BaseName + ".md");

    public string TextPath => Path.Combine(Directory, BaseName + ".txt");

    public string JsonPath => Path.Combine(Directory, BaseName + ".json");
}

/// <summary>
/// Chooses a writable folder for the report: the folder next to the exe by default, the folder
/// the user asked for, and the temporary folder when the chosen place is read-only (EC-006).
/// </summary>
public static class ReportPaths
{
    public const string FallbackFolderName = "SysInfoDeep-reports";

    public static ReportTarget Resolve(
        string? outDirectory,
        string? reportFile,
        string defaultBaseName,
        bool alsoJson,
        string? executableDirectory = null,
        Func<string, bool>? canWrite = null,
        string? workingDirectory = null)
    {
        string exeDirectory = executableDirectory ?? AppContext.BaseDirectory;
        string currentDirectory = workingDirectory ?? Environment.CurrentDirectory;

        string directory;
        string baseName = Sanitize(defaultBaseName);

        if (!string.IsNullOrWhiteSpace(reportFile))
        {
            string full = Path.GetFullPath(reportFile, currentDirectory);
            string? parent = Path.GetDirectoryName(full);
            directory = string.IsNullOrWhiteSpace(parent) ? currentDirectory : parent;
            string fileName = Path.GetFileNameWithoutExtension(full);
            if (!string.IsNullOrWhiteSpace(fileName))
            {
                baseName = Sanitize(fileName);
            }
        }
        else if (!string.IsNullOrWhiteSpace(outDirectory))
        {
            directory = Path.GetFullPath(outDirectory, currentDirectory);
        }
        else
        {
            // Double click on a flash drive: reports belong next to the exe (FR-024).
            directory = exeDirectory;
        }

        // A caller-supplied canWrite (tests) means real probing would have side effects.
        bool probeReasons = canWrite is null;
        canWrite ??= IsWritable;

        if (canWrite(directory))
        {
            return new ReportTarget { Directory = directory, BaseName = baseName, AlsoJson = alsoJson };
        }

        string firstReason = probeReasons ? DescribeWriteProblem(directory) : "нет доступа";

        string tempDirectory = Path.Combine(Path.GetTempPath(), FallbackFolderName);
        if (canWrite(tempDirectory))
        {
            return new ReportTarget
            {
                Directory = tempDirectory,
                BaseName = baseName,
                AlsoJson = alsoJson,
                FallbackUsed = true,
                FallbackReason = $"Папка «{directory}» недоступна для записи ({firstReason}), отчёт сохранён во временную папку.",
            };
        }

        string secondReason = probeReasons ? DescribeWriteProblem(tempDirectory) : "нет доступа";

        // Portable fallback: next to the exe is often writable even when temp is blocked by AV.
        if (!string.Equals(directory, exeDirectory, StringComparison.OrdinalIgnoreCase) && canWrite(exeDirectory))
        {
            return new ReportTarget
            {
                Directory = exeDirectory,
                BaseName = baseName,
                AlsoJson = alsoJson,
                FallbackUsed = true,
                FallbackReason = $"Папка «{directory}» недоступна для записи ({firstReason}), отчёт сохранён рядом с программой.",
            };
        }

        string current = Path.Combine(Environment.CurrentDirectory, FallbackFolderName);
        if (canWrite(current))
        {
            return new ReportTarget
            {
                Directory = current,
                BaseName = baseName,
                AlsoJson = alsoJson,
                FallbackUsed = true,
                FallbackReason = $"Папки «{directory}» ({firstReason}) и «{tempDirectory}» ({secondReason}) недоступны для записи, отчёт сохранён в «{current}».",
            };
        }

        throw new IOException($"Нет папки, доступной для записи: проверены «{directory}», «{tempDirectory}» и «{current}».");
    }

    /// <summary>Short technical reason for the report footer; never shown as the main message.</summary>
    private static string DescribeWriteProblem(string directory)
    {
        string probe = Path.Combine(directory, ".sysinfodeep-write-probe-" + Guid.NewGuid().ToString("N"));
        try
        {
            System.IO.Directory.CreateDirectory(directory);
            using var stream = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            stream.WriteByte(0x20);
            return "запись прошла";
        }
        catch (Exception ex)
        {
            return ex.GetType().Name + ": " + ex.Message;
        }
        finally
        {
            try
            {
                if (File.Exists(probe))
                {
                    File.Delete(probe);
                }
            }
            catch (Exception)
            {
                // A leftover probe file does not make the folder unusable.
            }
        }
    }

    /// <summary>Checks writability by creating the folder and a probe file, then removing it.</summary>
    public static bool IsWritable(string directory)
    {
        string probe = Path.Combine(directory, ".sysinfodeep-write-probe-" + Guid.NewGuid().ToString("N"));
        try
        {
            System.IO.Directory.CreateDirectory(directory);
            using (var stream = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.WriteByte(0x20);
            }

            return true;
        }
        catch (Exception)
        {
            return false;
        }
        finally
        {
            try
            {
                if (File.Exists(probe))
                {
                    File.Delete(probe);
                }
            }
            catch (Exception)
            {
                // A leftover probe file does not make the folder unusable.
            }
        }
    }

    private static string Sanitize(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(name.Select(c => invalid.Contains(c) ? '-' : c).ToArray());
        return cleaned.Trim().Trim('.');
    }
}
