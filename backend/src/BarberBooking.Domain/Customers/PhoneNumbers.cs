namespace BarberBooking.Domain.Customers;

/// <summary>
/// Normalises phone numbers to one stored format (E.164, e.g. "+38344123456"), so the same customer is
/// found however they type their number. Customers are identified per shop by this value.
///
/// Kosovo (+383) numbers have 8 national digits (44 123 456, 38 123 456). Accepted spellings include
/// "044 123 456", "044-123-456", "+383 44 123 456", "00383 44 123 456", "+383 044 123 456" and "44123456".
/// Foreign numbers (many customers live abroad) must start with + or 00 and are kept as E.164.
/// </summary>
public static class PhoneNumbers
{
    public const string KosovoCountryCode = "383";

    public static bool TryNormalize(string? input, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(input)) return false;

        var text = input.Trim();
        var hasPlus = text.StartsWith('+');

        // Only digits and common separators are allowed (a single leading + is handled above).
        foreach (var c in hasPlus ? text[1..] : text)
        {
            if (!char.IsAsciiDigit(c) && c is not (' ' or '-' or '.' or '/' or '(' or ')'))
                return false;
        }

        var digits = string.Concat(text.Where(char.IsAsciiDigit));
        string international;

        if (hasPlus)
            international = digits;
        else if (digits.StartsWith("00"))
            international = digits[2..];
        else if (digits.Length == 9 && digits[0] == '0')
            international = KosovoCountryCode + digits[1..];        // 044 123 456
        else if (digits.Length == 11 && digits.StartsWith(KosovoCountryCode))
            international = digits;                                  // 383 44 123 456 without +
        else if (digits.Length == 8 && digits[0] != '0')
            international = KosovoCountryCode + digits;              // 44 123 456 without the leading 0
        else
            return false;

        if (international.StartsWith(KosovoCountryCode))
        {
            var national = international[KosovoCountryCode.Length..];
            if (national.Length == 9 && national[0] == '0') national = national[1..];   // +383 044 ...
            if (national.Length != 8 || national[0] == '0') return false;
            normalized = "+" + KosovoCountryCode + national;
            return true;
        }

        // Other countries: E.164 allows at most 15 digits; no country code starts with 0.
        if (international.Length is < 8 or > 15 || international[0] == '0') return false;
        normalized = "+" + international;
        return true;
    }
}
