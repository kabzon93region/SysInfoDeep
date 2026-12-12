using SysInfoDeep.Core.Analysis;
using Xunit;

namespace SysInfoDeep.Tests;

/// <summary>
/// Number formatting for sizes (SC-005): the same digits, thousands of a comma and a space before
/// the unit, whichever base the caller uses.
/// </summary>
public sealed class FormatTests
{
    [Theory]
    [InlineData(500_107_862_016, "500 ГБ")]
    [InlineData(1_500_000_000, "1,5 ГБ")]
    [InlineData(123_456_789, "123 МБ")]
    [InlineData(999, "999 Б")]
    public void Bytes_UsesDecimalUnits(long bytes, string expected) =>
        Assert.Equal(expected, Format.Bytes(bytes));

    [Theory]
    [InlineData(16_106_127_360, "15 ГБ")]
    [InlineData(107_374_182_400, "100 ГБ")]
    [InlineData(4_194_304, "4 МБ")]
    public void BytesBinary_UsesBinaryUnits(long bytes, string expected) =>
        Assert.Equal(expected, Format.BytesBinary(bytes));
}
