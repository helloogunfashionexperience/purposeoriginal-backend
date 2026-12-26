using PurposeOriginal.Api.Infrastructure.Common;

namespace PurposeOriginal.Api.Tests.Unit;

public class PhoneNumberTests
{
    [Theory]
    [InlineData("08031234567", "+2348031234567")]
    [InlineData("0803 123 4567", "+2348031234567")]
    [InlineData("0803-123-4567", "+2348031234567")]
    [InlineData("8031234567", "+2348031234567")]
    [InlineData("2348031234567", "+2348031234567")]
    [InlineData("+234 803 123 4567", "+2348031234567")]
    [InlineData("+234 (0) 803 123 4567", "+2348031234567")]
    [InlineData("002348031234567", "+2348031234567")]
    [InlineData("+44 7911 123456", "+447911123456")]
    public void Valid_numbers_become_e164(string input, string expected)
    {
        Assert.True(PhoneNumber.TryNormalize(input, out var e164));
        Assert.Equal(expected, e164);
    }

    [Theory]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("0803123456")]       // one digit short
    [InlineData("0603 123 4567")]    // not a mobile prefix
    [InlineData("0803ABC4567")]
    [InlineData("080+31234567")]
    [InlineData("+0123456789")]
    public void Invalid_numbers_are_rejected(string input) =>
        Assert.False(PhoneNumber.TryNormalize(input, out _));
}
