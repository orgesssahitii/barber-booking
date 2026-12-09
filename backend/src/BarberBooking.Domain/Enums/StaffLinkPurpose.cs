namespace BarberBooking.Domain.Enums;

/// <summary>Why a set-password link exists.</summary>
public enum StaffLinkPurpose
{
    /// <summary>Created by the owner in the settings (first login, or a new password on request). 48 hours.</summary>
    Invitation = 0,

    /// <summary>Asked for on the login page ("Forgot password?") and sent by email. 1 hour.</summary>
    PasswordReset = 1
}
