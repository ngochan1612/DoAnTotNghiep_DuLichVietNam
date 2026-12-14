using FluentAssertions;
using TourV.Domain.Users;

namespace TourV.UnitTests.Users;

/// <summary>Account phone number (decided 2026-12-04): optional, Vietnamese mobile only, stored as 0xxxxxxxxx.</summary>
public class VietnamPhoneTests
{
    [Theory]
    [InlineData("0912345678", "0912345678")]
    [InlineData("0912 345 678", "0912345678")]
    [InlineData("091.234.5678", "0912345678")]
    [InlineData("0912-345-678", "0912345678")]
    [InlineData("+84 912 345 678", "0912345678")]
    [InlineData("+84912345678", "0912345678")]
    [InlineData("84912345678", "0912345678")]
    [InlineData("  0388888888 ", "0388888888")]
    [InlineData("0567123456", "0567123456")]
    [InlineData("0701234567", "0701234567")]
    [InlineData("0812345678", "0812345678")]
    public void Vietnamese_mobile_numbers_are_stored_as_ten_digits(string input, string expected) =>
        VietnamPhone.Normalize(input).Should().Be(expected);

    [Theory]
    [InlineData("12345")]          // too short
    [InlineData("09123456789")]    // 11 digits
    [InlineData("0212345678")]     // landline-like prefix 02
    [InlineData("0112345678")]     // 01x prefixes were retired
    [InlineData("0612345678")]
    [InlineData("+1 415 555 0100")] // foreign number
    [InlineData("+840912345678")]  // +84 then the leading 0: 11 digits after the country code
    [InlineData("09a2345678")]
    [InlineData("0912+345678")]
    [InlineData("(091) 2345678")]
    public void Anything_else_is_rejected(string input) => VietnamPhone.Normalize(input).Should().BeNull();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Empty_means_no_number_and_is_allowed(string? input)
    {
        VietnamPhone.Normalize(input).Should().BeNull();
        VietnamPhone.IsEmptyOrValid(input).Should().BeTrue();
    }

    [Fact]
    public void A_typed_number_must_be_valid()
    {
        VietnamPhone.IsEmptyOrValid("0912 345 678").Should().BeTrue();
        VietnamPhone.IsEmptyOrValid("0123").Should().BeFalse();
    }
}
