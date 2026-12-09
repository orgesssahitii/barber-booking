using BarberBooking.Application.Common.Emails;
using BarberBooking.Application.Settings.Invitations;
using BarberBooking.Web.Localization;

namespace BarberBooking.Web.Emails.Staff;

public sealed class PasswordResetTemplate : EmailTemplate<PasswordResetEmail, PasswordResetBody>
{
    /// <summary>The set-password page under its reset name; the token is filled in by the sender.</summary>
    public static string Link(EmailContext email) =>
        email.Links.Absolute(SitePages.ResetPassword(email.Language) + "?token=" + EmailSecret.Placeholder);

    protected override string Subject(PasswordResetEmail model, EmailContext email) => email.Texts.ResetSubject(email.Shop.Name);

    protected override void WriteText(PasswordResetEmail model, EmailContext email, PlainTextWriter text) => text
        .Line(email.Texts.Greeting(model.StaffName))
        .Line()
        .Line(email.Texts.ResetIntro(email.Shop.Name))
        .Line()
        .Link(email.Texts.ResetButton, Link(email))
        .Line()
        .Line(email.Texts.ResetExpiry(EmailFormat.ShortDateTime(model.ExpiresLocal, email.Language)))
        .Line(email.Texts.ResetIgnore);
}
