using BarberBooking.Application.Common.Emails;
using BarberBooking.Application.Emails;
using BarberBooking.Web.Localization;

namespace BarberBooking.Web.Emails.Appointments;

/// <summary>Links and text pieces shared by the appointment emails (HTML and plain text).</summary>
public static class AppointmentEmailParts
{
    /// <summary>The customer's manage page, with the token as a placeholder (filled in by the sender).</summary>
    public static string ManageUrl(EmailContext email) =>
        email.Links.Absolute(SitePages.ManageBookingTemplate(email.Language).Replace("{token}", EmailSecret.Placeholder));

    public static string BookingUrl(EmailContext email) => email.Links.Absolute(SitePages.Path(SitePage.Booking, email.Language));

    /// <summary>"You can change online until ..." while possible, else "call us".</summary>
    public static string ChangeNote(AppointmentEmailDetails appointment, EmailContext email) =>
        appointment.ChangeDeadlineLocal is { } deadline
            ? email.Texts.ChangeUntil(EmailFormat.ShortDateTime(deadline, email.Language))
            : email.Texts.ChangeByPhone;

    /// <summary>The appointment as "Label: value" lines.</summary>
    public static PlainTextWriter Details(this PlainTextWriter text, AppointmentEmailDetails appointment, EmailContext email, bool withPrice = true)
    {
        var texts = email.Texts;
        text.Line()
            .Field(texts.Service, appointment.ServiceName)
            .Field(texts.Staff, appointment.StaffName)
            .Field(texts.Date, EmailFormat.Date(appointment.StartLocal, email.Language))
            .Field(texts.Time, $"{EmailFormat.Time(appointment.StartLocal)} – {EmailFormat.Time(appointment.EndLocal)}");
        if (withPrice)
            text.Field(texts.Price, EmailFormat.Price(appointment.Price, email.Language));
        return text.Field(texts.Address, email.Shop.Address).Line();
    }
}
