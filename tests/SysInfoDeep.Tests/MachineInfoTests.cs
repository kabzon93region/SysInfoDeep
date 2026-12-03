using SysInfoDeep.Core.Models;
using Xunit;

namespace SysInfoDeep.Tests;

public sealed class MachineInfoTests
{
    [Theory]
    [InlineData("string")]
    [InlineData("Default string")]
    [InlineData("To be filled by O.E.M.")]
    [InlineData("System Serial Number")]
    [InlineData("")]
    public void PlaceholderFirmwareSerial_IsNotUsedInShortId(string serial)
    {
        var machine = Machine(serial);

        Assert.Equal("ADMIN", machine.ShortId);
    }

    [Fact]
    public void RealSerial_AddsLastSixCharacters()
    {
        var machine = Machine("CZC1234ABCD");

        Assert.Equal("ADMIN-34ABCD", machine.ShortId);
    }

    private static MachineInfo Machine(string serial) => new()
    {
        HostName = "ADMIN",
        OsName = "Windows 10 Pro",
        OsVersion = "22H2",
        Architecture = "X64",
        BiosSerial = serial,
        IsElevated = true,
        UserName = "tester",
        ToolVersion = "0.1.0-m0",
        RuntimeVersion = ".NET 8.0",
    };
}
