using System.Reflection;
using System.Security.Cryptography;

namespace SysInfoDeep.Storage;

/// <summary>Where the bundled FlashTester came from and whether its hash is known-good.</summary>
public sealed record FlashTesterBinary(string Path, string Source, string Sha256, string Version);

/// <summary>
/// Finds the bundled FlashTester (FR-011, FR-024). The exe is embedded in this assembly and is
/// extracted to %TEMP% on first use; a sibling flashtester.exe next to SysInfoDeep.exe wins,
/// which is the portable-folder fallback when extraction is blocked (antivirus, read-only media).
/// </summary>
public static class FlashTesterLocator
{
    public const string ExpectedVersion = "v0.4.1";

    /// <summary>SHA-256 of the pinned release binary; re-verified after every extraction.</summary>
    public const string ExpectedSha256 = "32426283c61ff9dd35dac80f69d8d721957f8b474e11fb43a94ce9b4c6adb835";

    private const string BinaryResource = "SysInfoDeep.Storage.flashtester.exe";
    private const string LicenseResource = "SysInfoDeep.Storage.FlashTester.LICENSE.txt";
    private const string ReadmeResource = "SysInfoDeep.Storage.FlashTester.README.md";

    public static FlashTesterBinary? Locate(out string note)
    {
        note = string.Empty;
        var assembly = typeof(FlashTesterLocator).Assembly;

        using var stream = assembly.GetManifestResourceStream(BinaryResource);
        if (stream is null)
        {
            note = "Встроенный FlashTester не найден в сборке (ошибка упаковки).";
            return null;
        }

        byte[] embedded = ReadAll(stream);
        string embeddedHash = Hash(embedded);

        // 1. Portable folder: a real file next to the exe wins (FR-024 fallback).
        string sibling = Path.Combine(AppContext.BaseDirectory, "flashtester.exe");
        if (File.Exists(sibling))
        {
            string siblingHash = HashFile(sibling);
            if (siblingHash == ExpectedSha256)
            {
                return new FlashTesterBinary(sibling, "портативная папка", siblingHash, ExpectedVersion);
            }

            note = "Рядом с exe лежит flashtester.exe с другим SHA-256; используется встроенная копия.";
        }

        // 2. Extracted copy in %TEMP%, keyed by version and hash.
        string tempDirectory = Path.Combine(Path.GetTempPath(), "SysInfoDeep", "flashtester-" + ExpectedVersion.TrimStart('v'));
        string extracted = Path.Combine(tempDirectory, "flashtester.exe");

        try
        {
            Directory.CreateDirectory(tempDirectory);
            if (File.Exists(extracted) && HashFile(extracted) == embeddedHash)
            {
                return new FlashTesterBinary(extracted, "временная папка (извлечён из exe)", embeddedHash, ExpectedVersion);
            }

            File.WriteAllBytes(extracted, embedded);
            string writtenHash = HashFile(extracted);
            if (writtenHash != embeddedHash)
            {
                note = "Извлечённый flashtester.exe не совпал по SHA-256.";
                return null;
            }

            return new FlashTesterBinary(extracted, "временная папка (только что извлечён из exe)", writtenHash, ExpectedVersion);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            note = "Извлечь FlashTester во временную папку не удалось: " + ex.Message;
        }

        // 3. Last resort: drop it next to the exe (portable folder fallback).
        try
        {
            string fallback = Path.Combine(AppContext.BaseDirectory, "flashtester.exe");
            File.WriteAllBytes(fallback, embedded);
            string fallbackHash = HashFile(fallback);
            if (fallbackHash == embeddedHash)
            {
                note = "FlashTester извлечён рядом с exe (портативная папка).";
                return new FlashTesterBinary(fallback, "папка с exe", fallbackHash, ExpectedVersion);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            note += " Записать flashtester.exe рядом с программой тоже не удалось: " + ex.Message;
        }

        return null;
    }

    public static string GetLicenseText() => ReadResourceText(LicenseResource);

    public static string GetReadmeText() => ReadResourceText(ReadmeResource);

    private static string ReadResourceText(string name)
    {
        using var stream = typeof(FlashTesterLocator).Assembly.GetManifestResourceStream(name);
        if (stream is null)
        {
            return string.Empty;
        }

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static byte[] ReadAll(Stream stream)
    {
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    private static string Hash(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    private static string HashFile(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    /// <summary>Version string of the embedded tool, for the report header.</summary>
    public static string ToolVersion => ExpectedVersion;
}
