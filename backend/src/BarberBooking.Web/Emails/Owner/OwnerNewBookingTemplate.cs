using System.Globalization;
using BarberBooking.Application.Emails;
using BarberBooking.Web.Localization;

namespace BarberBooking.Web.Emails.Owner;

/// <summary>"New online booking" to an owner who asked for it. Customer details included: the owner's own data.</summary>
public sealed class OwnerNewBookingTemplate : EmailTemplate<OwnerNewBookingEmail, OwnerNewBookingBody>
{
    /// <summary>The day in the dashboard with the booking's panel open (login required).</summary>
    public static string DashboardUrl(OwnerNewBookingEmail model, EmailContext email) => email.Links.Absolute(
        $"{SitePages.Dashboard}/day/{model.LocalDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}?appointment={model.Appointment.AppointmentId}");

    public static string SubjectLine(OwnerNewBookingEmail model, EmailContext email) => email.Texts.OwnerSubject(
        model.Appointment.CustomerName, EmailFormat.ShortDate(model.Appointment.StartLocal, email.Language), EmailFormat.Time(model.Appointment.StartLocal));

    protected override string Subject(OwnerNewBookingEmail model, EmailContext email) => SubjectLine(model, email);

    protected override void WriteText(OwnerNewBookingEmail model, EmailContext email, PlainTextWriter text) => text
        .Line(email.Texts.Greeting(model.OwnerName))
        .Line()
        .Line(email.Texts.OwnerIntro)
        .Line()
        .Field(email.Texts.Customer, model.Appointment.CustomerName)
        .Field(email.Texts.Phone, model.CustomerPhone)
        .Field(email.Texts.EmailLabel, model.CustomerEmail)
        .Field(email.Texts.Service, model.Appointment.ServiceName)
        .Field(email.Texts.Staff, model.Appointment.StaffName)
        .Field(email.Texts.Date, EmailFormat.Date(model.Appointment.StartLocal, email.Language))
        .Field(email.Texts.Time, $"{EmailFormat.Time(model.Appointment.StartLocal)} – {EmailFormat.Time(model.Appointment.EndLocal)}")
        .Field(email.Texts.Price, EmailFormat.Price(model.Appointment.Price, email.Language))
        .Field(email.Texts.Notes, model.Notes)
        .Line()
        .Link(email.Texts.OwnerButton, DashboardUrl(model, email))
        .Line()
        .Line(email.Texts.OwnerSettingsNote);
}
