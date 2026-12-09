namespace BarberBooking.Domain.Enums;

/// <summary>Why an email was written. Stored as text in the outbox, so new kinds never renumber old rows.</summary>
public enum EmailKind
{
    /// <summary>A test message (Development only), to check templates and the mail server.</summary>
    Test = 0,
    BookingConfirmation = 1,
    RescheduleConfirmation = 2,
    CancellationConfirmation = 3,
    Reminder = 4,
    PasswordReset = 5,
    OwnerNewBooking = 6
}
