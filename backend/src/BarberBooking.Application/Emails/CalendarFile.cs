using System.Globalization;
using System.Text;

namespace BarberBooking.Application.Emails;

/// <summary>
/// An .ics file (RFC 5545) with one event, attached to confirmations so the customer can add the
/// appointment to their calendar with one tap. Times in UTC (no time zone definitions needed). The UID
/// stays the same for an appointment, and a higher SEQUENCE marks a newer version, so importing the
/// file from a change email updates the event instead of adding a second one. Never contains the
/// manage token (attachments are stored as they are; see EmailSecret).
/// </summary>
public static class CalendarFile
{
    public const string ContentType = "text/calendar; charset=utf-8; method=PUBLISH";

    public static byte[] Create(
        int appointmentId, int sequence, DateTime stampUtc, DateTime startUtc, DateTime endUtc,
        string summary, string? location, string? description)
    {
        var text = new StringBuilder();
        void Line(string content) => text.Append(Fold(content)).Append("\r\n");

        Line("BEGIN:VCALENDAR");
        Line("VERSION:2.0");
        Line("PRODID:-//BarberBooking//Appointments//EN");
        Line("CALSCALE:GREGORIAN");
        Line("METHOD:PUBLISH");
        Line("BEGIN:VEVENT");
        Line($"UID:appointment-{appointmentId}@barberbooking");
        Line($"SEQUENCE:{sequence}");
        Line($"DTSTAMP:{Utc(stampUtc)}");
        Line($"DTSTART:{Utc(startUtc)}");
        Line($"DTEND:{Utc(endUtc)}");
        Line($"SUMMARY:{Escape(summary)}");
        if (!string.IsNullOrWhiteSpace(location))
            Line($"LOCATION:{Escape(location)}");
        if (!string.IsNullOrWhiteSpace(description))
            Line($"DESCRIPTION:{Escape(description)}");
        Line("STATUS:CONFIRMED");
        Line("END:VEVENT");
        Line("END:VCALENDAR");

        return Encoding.UTF8.GetBytes(text.ToString());
    }

    private static string Utc(DateTime utc) => utc.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);

    /// <summary>Text values: backslash, semicolon, comma and line breaks are escaped.</summary>
    public static string Escape(string value) => value
        .Replace("\\", "\\\\")
        .Replace(";", "\\;")
        .Replace(",", "\\,")
        .Replace("\r\n", "\\n")
        .Replace("\n", "\\n");

    /// <summary>Lines longer than 75 bytes (UTF-8) continue on the next line after a space; characters are never split.</summary>
    public static string Fold(string line)
    {
        if (Encoding.UTF8.GetByteCount(line) <= 75)
            return line;

        var folded = new StringBuilder();
        var bytes = 0;
        var limit = 75;
        foreach (var rune in line.EnumerateRunes())
        {
            var size = rune.Utf8SequenceLength;
            if (bytes + size > limit)
            {
                folded.Append("\r\n ");
                bytes = 0;
                limit = 74;   // the leading space counts
            }
            folded.Append(rune.ToString());
            bytes += size;
        }
        return folded.ToString();
    }
}
