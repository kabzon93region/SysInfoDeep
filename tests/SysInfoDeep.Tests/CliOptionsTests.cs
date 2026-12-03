using SysInfoDeep.Cli;
using Xunit;

namespace SysInfoDeep.Tests;

/// <summary>Command line behaviour that the help and the safety rules promise (FR-023, FR-012).</summary>
public sealed class CliOptionsTests
{
    [Fact]
    public void NoArguments_RunsQuickCheckWithReportsNextToExe()
    {
        var options = CliOptions.Parse(Array.Empty<string>());

        Assert.Null(options.Error);
        Assert.Null(options.ProbeDisk);
        Assert.Null(options.ReportFile);
        Assert.False(options.IsBatch);
    }

    [Fact]
    public void ProbeWithoutConsent_IsRejected()
    {
        var options = CliOptions.Parse(new[] { "--probe", "1" });

        Assert.NotNull(options.Error);
        Assert.Contains("--i-understand-data-loss", options.Error);
    }

    [Fact]
    public void ProbeWithConsent_IsAccepted()
    {
        var options = CliOptions.Parse(new[] { "--probe", "1", "--i-understand-data-loss" });

        Assert.Null(options.Error);
        Assert.Equal(1, options.ProbeDisk);
        Assert.True(options.ConsentGiven);
    }

    [Fact]
    public void ProbeWithoutDiskNumber_IsRejected()
    {
        var options = CliOptions.Parse(new[] { "--probe", "--i-understand-data-loss" });

        Assert.NotNull(options.Error);
    }

    [Fact]
    public void ReportAndOutputFolder_AreParsed()
    {
        var options = CliOptions.Parse(new[] { "--report", "passport", "--out", "C:\\reports", "--json" });

        Assert.Null(options.Error);
        Assert.Equal("passport", options.ReportFile);
        Assert.Equal("C:\\reports", options.OutDirectory);
        Assert.True(options.AlsoJson);
    }

    [Fact]
    public void BatchAndReportTogether_AreRejected()
    {
        var options = CliOptions.Parse(new[] { "--batch-dir", "D:\\batch", "--report", "x" });

        Assert.NotNull(options.Error);
    }

    [Fact]
    public void UnknownArgument_IsRejectedWithHint()
    {
        var options = CliOptions.Parse(new[] { "--something" });

        Assert.NotNull(options.Error);
        Assert.Contains("--help", options.Error);
    }

    [Fact]
    public void HelpAndVersion_AreRecognised()
    {
        Assert.True(CliOptions.Parse(new[] { "--help" }).ShowHelp);
        Assert.True(CliOptions.Parse(new[] { "-h" }).ShowHelp);
        Assert.True(CliOptions.Parse(new[] { "--version" }).ShowVersion);
        Assert.True(CliOptions.Parse(new[] { "--licenses" }).ShowLicenses);
    }

    [Fact]
    public void ProbeTimeout_IsParsedAndValidated()
    {
        var good = CliOptions.Parse(new[] { "--probe", "2", "--i-understand-data-loss", "--probe-timeout", "120" });
        Assert.Null(good.Error);
        Assert.Equal(TimeSpan.FromSeconds(120), good.ProbeTimeout);

        var bad = CliOptions.Parse(new[] { "--probe-timeout", "abc" });
        Assert.NotNull(bad.Error);
    }
}
