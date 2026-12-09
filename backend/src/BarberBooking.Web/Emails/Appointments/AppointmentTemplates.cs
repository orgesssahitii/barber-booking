using BarberBooking.Application.Emails;

namespace BarberBooking.Web.Emails.Appointments;

public sealed class BookingConfirmationTemplate : EmailTemplate<BookingConfirmationEmail, BookingConfirmationBody>
{
    protected override string Subject(BookingConfirmationEmail model, EmailContext email) => email.Texts.ConfirmationSubject(
        model.Appointment.ServiceName, EmailFormat.ShortDate(model.Appointment.StartLocal, email.Language), EmailFormat.Time(model.Appointment.StartLocal));

    protected override void WriteText(BookingConfirmationEmail model, EmailContext email, PlainTextWriter text) => text
        .Line(email.Texts.Greeting(model.Appointment.CustomerName))
        .Line()
        .Line(email.Texts.ConfirmationIntro)
        .Details(model.Appointment, email)
        .Link(email.Texts.ManageBooking, AppointmentEmailParts.ManageUrl(email))
        .Line()
        .Line(AppointmentEmailParts.ChangeNote(model.Appointment, email))
        .Line(email.Texts.CalendarAttached);
}

public sealed class AppointmentChangedTemplate : EmailTemplate<AppointmentChangedEmail, AppointmentChangedBody>
{
    protected override string Subject(AppointmentChangedEmail model, EmailContext email) => email.Texts.ChangedSubject(
        EmailFormat.ShortDate(model.Appointment.StartLocal, email.Language), EmailFormat.Time(model.Appointment.StartLocal));

    protected override void WriteText(AppointmentChangedEmail model, EmailContext email, PlainTextWriter text)
    {
        text.Line(email.Texts.Greeting(model.Appointment.CustomerName))
            .Line()
            .Line(model.ByShop ? email.Texts.ChangedIntroByShop(email.Shop.Name) : email.Texts.ChangedIntroByCustomer)
            .Details(model.Appointment, email);
        if (model.ByShop)
            text.Line(email.Texts.ChangedByShopNote).Line();
        text.Link(email.Texts.ManageBooking, AppointmentEmailParts.ManageUrl(email))
            .Line()
            .Line(AppointmentEmailParts.ChangeNote(model.Appointment, email))
            .Line(email.Texts.CalendarAttached);
    }
}

public sealed class AppointmentCancelledTemplate : EmailTemplate<AppointmentCancelledEmail, AppointmentCancelledBody>
{
    protected override string Subject(AppointmentCancelledEmail model, EmailContext email) => email.Texts.CancelledSubject(
        model.Appointment.ServiceName, EmailFormat.ShortDate(model.Appointment.StartLocal, email.Language));

    protected override void WriteText(AppointmentCancelledEmail model, EmailContext email, PlainTextWriter text)
    {
        text.Line(email.Texts.Greeting(model.Appointment.CustomerName))
            .Line()
            .Line(model.ByShop ? email.Texts.CancelledIntroByShop(email.Shop.Name) : email.Texts.CancelledIntroByCustomer)
            .Details(model.Appointment, email, withPrice: false);
        if (model.ByShop)
            text.Line(email.Texts.CancelledByShopNote).Line();
        text.Link(email.Texts.BookAgain, AppointmentEmailParts.BookingUrl(email));
    }
}

public sealed class AppointmentReminderTemplate : EmailTemplate<AppointmentReminderEmail, AppointmentReminderBody>
{
    protected override string Subject(AppointmentReminderEmail model, EmailContext email) => email.Texts.ReminderSubject(
        model.Appointment.ServiceName, EmailFormat.ShortDate(model.Appointment.StartLocal, email.Language), EmailFormat.Time(model.Appointment.StartLocal));

    protected override void WriteText(AppointmentReminderEmail model, EmailContext email, PlainTextWriter text) => text
        .Line(email.Texts.Greeting(model.Appointment.CustomerName))
        .Line()
        .Line(email.Texts.ReminderIntro)
        .Details(model.Appointment, email)
        .Link(email.Texts.ManageBooking, AppointmentEmailParts.ManageUrl(email))
        .Line()
        .Line(AppointmentEmailParts.ChangeNote(model.Appointment, email));
}
