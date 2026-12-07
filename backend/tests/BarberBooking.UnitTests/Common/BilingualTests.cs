using BarberBooking.Application.Common;

namespace BarberBooking.UnitTests.Common;

public class BilingualTests
{
    [Theory]
    [InlineData("Qethje", "Haircut", "sq", "Qethje")]
    [InlineData("Qethje", "Haircut", "en", "Haircut")]
    [InlineData("Qethje", null, "en", "Qethje")]       // no English value -> Albanian
    [InlineData("Qethje", "", "en", "Qethje")]
    [InlineData("Qethje", "   ", "en", "Qethje")]
    [InlineData(null, "Haircut", "sq", null)]           // optional field without Albanian value
    [InlineData(null, "Haircut", "en", "Haircut")]
    [InlineData("Qethje", "Haircut", "de", "Qethje")]   // unknown language -> default (Albanian)
    public void Picks_english_only_when_wanted_and_present(string? albanian, string? english, string language, string? expected)
    {
        Assert.Equal(expected, Bilingual.Pick(albanian, english, language));
    }
}
