using BarberBooking.Domain.Customers;

namespace BarberBooking.UnitTests.Customers;

public class PhoneNumbersTests
{
    [Theory]
    [InlineData("044 123 456", "+38344123456")]
    [InlineData("044123456", "+38344123456")]
    [InlineData("044-123-456", "+38344123456")]
    [InlineData("044/123-456", "+38344123456")]
    [InlineData("+383 44 123 456", "+38344123456")]
    [InlineData("+38344123456", "+38344123456")]
    [InlineData("00383 44 123 456", "+38344123456")]
    [InlineData("+383 044 123 456", "+38344123456")]
    [InlineData("383 44 123 456", "+38344123456")]
    [InlineData("44 123 456", "+38344123456")]
    [InlineData("  049 555 666  ", "+38349555666")]
    [InlineData("038 123 456", "+38338123456")]          // Prishtina landline
    [InlineData("+49 151 23456789", "+4915123456789")]   // Germany
    [InlineData("0041 79 123 45 67", "+41791234567")]    // Switzerland
    public void Valid_numbers_are_normalised(string input, string expected)
    {
        Assert.True(PhoneNumbers.TryNormalize(input, out var normalized));
        Assert.Equal(expected, normalized);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("044 123 45")]          // too short
    [InlineData("044 123 4567")]        // too long for a local number
    [InlineData("+383 44 123 45")]      // 7 national digits
    [InlineData("+383 44 123 4567")]    // 9 national digits
    [InlineData("call me")]
    [InlineData("044 123 456 ext 2")]
    [InlineData("+0 123 456 789")]
    [InlineData("12345")]
    [InlineData("+44 12")]
    public void Invalid_numbers_are_rejected(string? input)
    {
        Assert.False(PhoneNumbers.TryNormalize(input, out _));
    }

    [Fact]
    public void Different_spellings_of_one_number_give_the_same_value()
    {
        string[] spellings = ["044 123 456", "+383 44 123 456", "00383-44-123-456", "+383 044 123 456"];

        var values = spellings.Select(s => PhoneNumbers.TryNormalize(s, out var n) ? n : null).Distinct().ToList();

        Assert.Equal(["+38344123456"], values);
    }
}
