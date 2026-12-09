using System.Text;

namespace BarberBooking.Web.Emails;

/// <summary>Builds the plain-text version of an email: short lines, "Label: value", links written out.</summary>
public sealed class PlainTextWriter
{
    private readonly StringBuilder _text = new();

    public PlainTextWriter Line(string text = "")
    {
        _text.Append(text).Append("\r\n");
        return this;
    }

    public PlainTextWriter Field(string label, string? value) => value is null ? this : Line($"{label}: {value}");

    public PlainTextWriter Link(string label, string url) => Line($"{label}:").Line(url);

    /// <summary>The shop's details at the bottom, as in the HTML footer.</summary>
    public PlainTextWriter Footer(EmailContext email)
    {
        var shop = email.Shop;
        Line().Line("--").Line(shop.Name);
        Field(email.Texts.Address, shop.Address);
        Field(email.Texts.Phone, shop.Phone);
        if (shop.MapsUrl is not null)
            Field(email.Texts.OpenInMaps, shop.MapsUrl);
        Field(email.Texts.Website, email.HomeUrl);
        return Line().Line(email.Texts.AutomaticFooter(shop.Name));
    }

    public override string ToString() => _text.ToString();
}
