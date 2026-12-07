using System.Buffers.Text;
using System.Security.Cryptography;

namespace BarberBooking.Application.Booking.Common;

/// <summary>Secret for the customer's manage link: 32 random bytes, URL-safe base64 (43 characters).</summary>
public static class ManageTokens
{
    public static string Create() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
}
