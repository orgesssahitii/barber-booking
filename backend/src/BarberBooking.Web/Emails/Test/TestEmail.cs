using BarberBooking.Application.Common.Emails;

namespace BarberBooking.Web.Emails.Test;

/// <summary>
/// A test email (Development only, POST /api/dev/test-email): shows the layout in a real mail app and
/// exercises the whole path, including a secret link filled in by the sender.
/// </summary>
public sealed record TestEmail(string Name, string WrittenLocal) : IEmailModel;

public sealed class TestEmailTemplate : EmailTemplate<TestEmail, TestEmailBody>
{
    public static string SecretLink(EmailContext email) => email.HomeUrl + "?check=" + EmailSecret.Placeholder;

    protected override string Subject(TestEmail model, EmailContext email) => email.Texts.TestSubject(email.Shop.Name);

    protected override void WriteText(TestEmail model, EmailContext email, PlainTextWriter text) => text
        .Line(email.Texts.Greeting(model.Name))
        .Line()
        .Line(email.Texts.TestIntro)
        .Line()
        .Field(email.Texts.TestLanguage, email.Language.NativeName)
        .Field(email.Texts.TestQueuedAt, model.WrittenLocal)
        .Line()
        .Link(email.Texts.TestSecretLink, SecretLink(email));
}
