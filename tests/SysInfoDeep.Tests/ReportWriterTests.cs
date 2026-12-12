using System.Security.Cryptography;
using System.Text;
using SysInfoDeep.Core.Models;
using SysInfoDeep.Core.Report;
using Xunit;

namespace SysInfoDeep.Tests;

/// <summary>Report guarantees: both .md and .txt are written and carry the required facts (FR-017, SC-006).</summary>
public sealed class ReportWriterTests
{
    [Fact]
    public void WritesBothFilesWithVerdictsAndHash()
    {
        var passport = TestData.Passport(
            TestData.Finding(ComponentId.Cpu, Verdict.Fake),
            TestData.Finding(ComponentId.Ram, Verdict.Ok),
            TestData.Finding(ComponentId.Storage, Verdict.Suspicious),
            TestData.Finding(ComponentId.Gpu, Verdict.Ok));

        string directory = TestPaths.CreateTempDirectory();
        try
        {
            var target = new ReportTarget { Directory = directory, BaseName = "report", AlsoJson = true };
            var files = ReportWriter.Write(passport, target);

            Assert.True(File.Exists(files.MarkdownPath));
            Assert.True(File.Exists(files.TextPath));
            Assert.True(File.Exists(files.JsonPath));

            string markdown = File.ReadAllText(files.MarkdownPath);
            string text = File.ReadAllText(files.TextPath);

            Assert.Contains("Сводка", markdown);
            Assert.Contains("ПОДДЕЛКА", markdown);
            Assert.Contains("Заявлено", markdown);
            Assert.Contains("SHA-256 данных", markdown);
            Assert.Contains("TEST-LAPTOP", markdown);
            Assert.Contains("SysInfoDeep 0.1.0-test", markdown);

            Assert.Contains("СВОДКА", text);
            Assert.Contains("ПОДДЕЛКА", text);
            Assert.Contains("SHA-256 данных", text);

            Assert.Equal(64, files.DataHash.Length);
            Assert.False(string.IsNullOrWhiteSpace(files.MarkdownHash));
            Assert.NotEqual(files.DataHash, files.MarkdownHash);
        }
        finally
        {
            TestPaths.Delete(directory);
        }
    }

    [Fact]
    public void DataHashIsStableAndMatchesSnapshotJson()
    {
        var passport = TestData.Passport(TestData.Finding(ComponentId.Cpu, Verdict.Ok));

        var snapshot = PassportSnapshot.FromPassport(passport);
        string json = snapshot.ToJson();
        string hash = PassportSnapshot.ComputeHash(json);
        string recomputed = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json))).ToLowerInvariant();

        Assert.Equal(hash, recomputed);
        Assert.Equal(hash, PassportSnapshot.ComputeHash(snapshot.ToJson()));
        Assert.Contains("\"overallVerdict\": \"OK\"", json);
    }

    [Fact]
    public void TextReportStaysPlainWithoutTablesOrIndentation()
    {
        // Owner's decision 2026-12-03: the .txt report has no tables and no indentation;
        // only paragraphs and list items that start with "- " (FR-017, SC-006).
        string longDetail = "длинная улика";
        string longLimitation = "длинное ограничение";
        for (int i = 0; i < 30; i++)
        {
            longDetail += " слово";
            longLimitation += " текст";
        }

        var finding = TestData.Finding(ComponentId.Storage, Verdict.Suspicious) with
        {
            Evidence = new[] { new Evidence("Диск", longDetail) },
            Limitations = new[] { longLimitation },
        };

        string text = ReportWriter.BuildText(TestData.Passport(finding), "{\"a\":1}", "hash");

        // Only the human-readable part is checked: the raw JSON block keeps its own indentation on purpose.
        int jsonStart = text.IndexOf("СЫРЫЕ ДАННЫЕ (JSON)", StringComparison.Ordinal);
        Assert.True(jsonStart > 0);
        string[] lines = text[..jsonStart].Split('\n');

        Assert.DoesNotContain(lines, line => line.StartsWith(' ') || line.StartsWith('\t'));
        Assert.DoesNotContain(lines, line => line.Contains("  - ", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("- Диск: длинная улика", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("- длинное ограничение", StringComparison.Ordinal));
        Assert.Contains("СВОДКА", text);
    }

    [Fact]
    public void MarkdownEscapesTablePipes()
    {
        var finding = TestData.Finding(ComponentId.Cpu, Verdict.Ok) with { Claimed = "имя|с|чертой" };
        var passport = TestData.Passport(finding);
        string directory = TestPaths.CreateTempDirectory();
        var target = new ReportTarget { Directory = directory, BaseName = "sysinfodeep-escape-test", AlsoJson = false };

        var files = ReportWriter.Write(passport, target);
        try
        {
            string markdown = File.ReadAllText(files.MarkdownPath);
            Assert.Contains("имя\\|с\\|чертой", markdown);
        }
        finally
        {
            TestPaths.Delete(directory);
        }
    }

    [Fact]
    public void MarkdownCarriesEveryRequiredSection()
    {
        var passport = TestData.Passport(TestData.Finding(ComponentId.Cpu, Verdict.Fake));
        string directory = TestPaths.CreateTempDirectory();
        try
        {
            var target = new ReportTarget { Directory = directory, BaseName = "sections", AlsoJson = false };
            var files = ReportWriter.Write(passport, target);
            string markdown = File.ReadAllText(files.MarkdownPath);

            Assert.NotEmpty(ReportWriter.RequiredSections);
            foreach (string section in ReportWriter.RequiredSections)
            {
                Assert.Contains(section, markdown);
            }
        }
        finally
        {
            TestPaths.Delete(directory);
        }
    }

    [Fact]
    public void ComputeFileHash_MatchesSha256OfTheBytes()
    {
        string path = Path.Combine(TestPaths.CreateTempDirectory(), "probe.bin");
        try
        {
            byte[] bytes = "SysInfoDeep"u8.ToArray();
            File.WriteAllBytes(path, bytes);
            string expected = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

            Assert.Equal(expected, PassportSnapshot.ComputeFileHash(path));
        }
        finally
        {
            TestPaths.Delete(Path.GetDirectoryName(path)!);
        }
    }

    [Fact]
    public void ComputeFileHash_IsEmptyWhenTheFileCannotBeRead()
    {
        // The portable FlashTester falls back to the embedded copy exactly when this returns empty.
        string missing = Path.Combine(Path.GetTempPath(), "sysinfodeep-missing-" + Guid.NewGuid().ToString("N"));

        Assert.Equal(string.Empty, PassportSnapshot.ComputeFileHash(missing));
    }
}

public sealed class ReportPathsTests
{
    [Fact]
    public void UnwritableRequestedFolder_FallsBackToTemp()
    {
        string requested = Path.Combine(Path.GetTempPath(), "sysinfodeep-readonly-" + Guid.NewGuid().ToString("N"));

        var target = ReportPaths.Resolve(
            outDirectory: requested,
            reportFile: null,
            defaultBaseName: "passport",
            alsoJson: false,
            canWrite: dir => dir == Path.Combine(Path.GetTempPath(), ReportPaths.FallbackFolderName));

        Assert.True(target.FallbackUsed);
        Assert.Equal(Path.Combine(Path.GetTempPath(), ReportPaths.FallbackFolderName), target.Directory);
        Assert.Contains("временную", target.FallbackReason);
    }

    [Fact]
    public void ReportFileSetsBaseNameAndFolder()
    {
        string exeDir = Path.GetTempPath();
        var target = ReportPaths.Resolve(
            outDirectory: null,
            reportFile: "passport",
            defaultBaseName: "ignored",
            alsoJson: false,
            executableDirectory: exeDir,
            canWrite: _ => true);

        Assert.Equal("passport.md", Path.GetFileName(target.MarkdownPath));
        Assert.Equal("passport.txt", Path.GetFileName(target.TextPath));
        Assert.False(target.FallbackUsed);
    }

    [Fact]
    public void IsWritable_ReturnsTrueForFreshFolder()
    {
        string directory = TestPaths.CreateTempDirectory();
        try
        {
            Assert.True(ReportPaths.IsWritable(directory));
        }
        finally
        {
            TestPaths.Delete(directory);
        }
    }

    [Fact]
    public void IsWritable_ReturnsFalseWhenPathIsAFile()
    {
        string directory = TestPaths.CreateTempDirectory();
        string file = Path.Combine(directory, "not-a-folder");
        File.WriteAllText(file, "x");
        try
        {
            Assert.False(ReportPaths.IsWritable(file));
        }
        finally
        {
            TestPaths.Delete(directory);
        }
    }

    [Fact]
    public void DefaultTargetIsNextToTheExe()
    {
        string exeDir = TestPaths.CreateTempDirectory();
        try
        {
            var target = ReportPaths.Resolve(null, null, "machine", alsoJson: false, executableDirectory: exeDir, canWrite: _ => true);

            Assert.Equal(exeDir, target.Directory);
            Assert.Equal("machine.md", Path.GetFileName(target.MarkdownPath));
        }
        finally
        {
            TestPaths.Delete(exeDir);
        }
    }

    [Fact]
    public void SanitizeFileName_ReplacesForbiddenCharactersAndTrims()
    {
        // The same rule the CLI applies to the host name and the batch short id.
        Assert.Equal("ПК-01", ReportPaths.SanitizeFileName(" ПК:01. "));
        Assert.Equal("TEST-LAPTOP", ReportPaths.SanitizeFileName("TEST-LAPTOP"));
    }

    [Fact]
    public void Resolve_SanitizesTheBaseName()
    {
        var target = ReportPaths.Resolve(
            outDirectory: null,
            reportFile: null,
            defaultBaseName: " ПК:01. ",
            alsoJson: false,
            executableDirectory: Path.GetTempPath(),
            canWrite: _ => true);

        Assert.Equal("ПК-01", target.BaseName);
        Assert.Equal("ПК-01.md", Path.GetFileName(target.MarkdownPath));
    }
}
