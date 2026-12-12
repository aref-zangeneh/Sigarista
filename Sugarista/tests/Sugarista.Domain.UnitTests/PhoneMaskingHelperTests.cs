using Sugarista.Domain.Common;

namespace Sugarista.Domain.UnitTests;

public class PhoneMaskingHelperTests
{
    [Theory]
    [InlineData("09123456789", "0912***6789")]
    [InlineData("+989123456789", "+989*****6789")]
    [InlineData("091234", "09***34")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void MaskMiddle_MasksMiddleDigitsSafely(string? input, string expected)
    {
        Assert.Equal(expected, PhoneMaskingHelper.MaskMiddle(input));
    }
}
