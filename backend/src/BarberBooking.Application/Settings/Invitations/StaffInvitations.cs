using System.Buffers.Text;
using System.Security.Cryptography;
using BarberBooking.Application.Common;
using BarberBooking.Application.Settings.Team;
using BarberBooking.Domain.Entities;
using BarberBooking.Domain.Enums;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.Application.Settings.Invitations;

public sealed record CreateInvitationCommand(int StaffId, string? Email);

public sealed class CreateInvitationCommandValidator : AbstractValidator<CreateInvitationCommand>
{
    public CreateInvitationCommandValidator()
    {
        RuleFor(c => c.Email).NotEmpty().MaximumLength(256).EmailAddress().OverridePropertyName("email");
    }
}

/// <summary>The secret goes into the link once and is never stored or shown again.</summary>
public sealed record CreatedInvitation(string Token, DateTime ExpiresUtc, SettingsStaffDto Staff);

/// <summary>What the set-password page shows before the password is chosen. IsPasswordReset: asked for by email.</summary>
public sealed record InvitationView(string StaffName, string ShopName, string? Email, bool IsPasswordReset = false);

/// <summary>
/// One-time set-password links for staff ("invite"). The owner creates one, copies it and sends it to the person
/// (WhatsApp, SMS; by email once emails exist). The link holds 32 random bytes; the database only keeps their
/// SHA-256 hash. A link works once, for 48 hours, and only while the person is active. A new link for the same
/// person replaces the old one. With an existing password the same link resets it. "Forgot password?" links
/// (<see cref="PasswordResetHandler"/>) are the same kind of row with Purpose = PasswordReset and 1 hour.
/// Setting a password with any link ends every other open link of that person.
/// </summary>
public sealed class StaffInvitationsHandler(
    IApplicationDbContext db,
    ICurrentShop currentShop,
    ICurrentUser currentUser,
    IStaffLogins logins,
    IValidator<CreateInvitationCommand> validator,
    TeamHandler team,
    TimeProvider clock)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(48);

    // ---------- owner side ----------

    public async Task<Result<CreatedInvitation>> CreateAsync(CreateInvitationCommand command, CancellationToken cancellationToken = default)
    {
        command = command with { Email = SettingsChanges.Clean(command.Email) };
        var validation = await validator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
            return validation.ToError("invitation.invalid");

        var staff = await db.Staff.SingleOrDefaultAsync(s => s.Id == command.StaffId, cancellationToken);
        if (staff is null)
            return TeamHandler.NotFound();
        if (!staff.IsActive)
            return Error.Conflict("staff.inactive", "Activate this person before creating a link.");
        if (staff.UserId is { } own && currentUser.UserId == own.ToString(System.Globalization.CultureInfo.InvariantCulture))
            return Error.Conflict("invitation.self", "You cannot create a link for your own login.");

        // Creates the login (no password yet = cannot sign in) or changes its email.
        var login = await logins.EnsureLoginAsync(staff.UserId, command.Email!, cancellationToken);
        if (!login.IsSuccess)
            return login.Error!;
        staff.UserId = login.Value;

        // One open link per person: the previous one stops working now.
        db.StaffInvitations.RemoveRange(await db.StaffInvitations
            .Where(i => i.StaffId == staff.Id && i.AcceptedUtc == null).ToListAsync(cancellationToken));

        var (invitation, token) = NewLink(staff, StaffLinkPurpose.Invitation, clock.GetUtcNow().UtcDateTime, Lifetime, currentUser.UserId);
        db.StaffInvitations.Add(invitation);
        await db.SaveChangesAsync(cancellationToken);

        var dto = (await team.ListAsync(cancellationToken)).Single(s => s.Id == staff.Id);
        return new CreatedInvitation(token, DateTime.SpecifyKind(invitation.ExpiresUtc, DateTimeKind.Utc), dto);
    }

    /// <summary>A new link: 32 random bytes go into the URL (returned once), only their SHA-256 hash is stored.</summary>
    internal static (StaffInvitation Invitation, string Token) NewLink(
        Staff staff, StaffLinkPurpose purpose, DateTime now, TimeSpan lifetime, string? createdBy)
    {
        var secret = RandomNumberGenerator.GetBytes(32);
        var invitation = new StaffInvitation
        {
            ShopId = staff.ShopId,
            StaffId = staff.Id,
            Purpose = purpose,
            TokenHash = SHA256.HashData(secret),
            CreatedUtc = now,
            ExpiresUtc = now + lifetime,
            CreatedBy = createdBy
        };
        return (invitation, Base64Url.EncodeToString(secret));
    }

    public async Task<Result<SettingsStaffDto>> RevokeAsync(int staffId, CancellationToken cancellationToken = default)
    {
        if (!await db.Staff.AnyAsync(s => s.Id == staffId, cancellationToken))
            return TeamHandler.NotFound();

        db.StaffInvitations.RemoveRange(await db.StaffInvitations
            .Where(i => i.StaffId == staffId && i.AcceptedUtc == null).ToListAsync(cancellationToken));
        await db.SaveChangesAsync(cancellationToken);
        return (await team.ListAsync(cancellationToken)).Single(s => s.Id == staffId);
    }

    // ---------- invited person's side (no login yet) ----------

    public async Task<InvitationView?> FindAsync(string? token, CancellationToken cancellationToken = default)
    {
        var invitation = await FindOpenAsync(token, cancellationToken);
        if (invitation is null)
            return null;

        var shopName = await db.Shops.Where(s => s.Id == invitation.ShopId).Select(s => s.Name).SingleAsync(cancellationToken);
        var email = (await logins.FindAsync([invitation.Staff.UserId!.Value], cancellationToken)).GetValueOrDefault(invitation.Staff.UserId.Value)?.Email;
        return new InvitationView(invitation.Staff.DisplayName, shopName, email, invitation.Purpose == StaffLinkPurpose.PasswordReset);
    }

    /// <summary>Sets the password and uses the link up. Returns the user id, so the page can sign the person in.</summary>
    public async Task<Result<int>> AcceptAsync(string? token, string? password, CancellationToken cancellationToken = default)
    {
        var invitation = await FindOpenAsync(token, cancellationToken);
        if (invitation is null)
            return InvalidLink();

        var userId = invitation.Staff.UserId!.Value;
        var problems = await logins.CheckPasswordAsync(userId, password ?? "");
        if (problems.Count > 0)
            return Error.Validation("invitation.password_invalid", "The password is not valid.",
                new Dictionary<string, string[]> { ["password"] = problems.ToArray() });

        // Use the link up first. AcceptedUtc is a concurrency token: the UPDATE says "WHERE AcceptedUtc IS NULL",
        // so when the same link is sent twice at once, only one request changes the row; the other gets 0 rows,
        // which EF reports as a concurrency exception. A link can never set two passwords.
        invitation.AcceptedUtc = clock.GetUtcNow().UtcDateTime;
        // Any other open link of this person (an older reset email, the owner's link) stops working now.
        db.StaffInvitations.RemoveRange(await db.StaffInvitations
            .Where(i => i.StaffId == invitation.StaffId && i.Id != invitation.Id && i.AcceptedUtc == null)
            .ToListAsync(cancellationToken));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return InvalidLink();
        }

        var set = await logins.SetPasswordAsync(userId, password!);
        return set.IsSuccess ? userId : set.Error!;
    }

    /// <summary>
    /// The open invitation for a link, or null. There is no shop yet (nobody is logged in), so this looks across
    /// shops by the hash, then works in the invitation's shop for the rest of the request.
    /// </summary>
    private async Task<StaffInvitation?> FindOpenAsync(string? token, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(token) || token.Length > 64)
            return null;
        byte[] secret;
        try
        {
            secret = Base64Url.DecodeFromChars(token);
        }
        catch (FormatException)
        {
            return null;
        }
        if (secret.Length != 32)
            return null;

        var hash = SHA256.HashData(secret);
        var now = clock.GetUtcNow().UtcDateTime;
        var invitation = await db.StaffInvitations
            .IgnoreQueryFilters([TenantFilter.Name])
            .Include(i => i.Staff)
            .SingleOrDefaultAsync(i => i.TokenHash == hash, cancellationToken);
        if (invitation is null || invitation.AcceptedUtc is not null || invitation.ExpiresUtc <= now
            || !invitation.Staff.IsActive || invitation.Staff.UserId is null)
            return null;

        currentShop.Use(invitation.ShopId);
        return invitation;
    }

    private static Error InvalidLink() =>
        Error.NotFound("invitation.invalid", "This link was already used, has expired or was replaced by a newer one.");
}
