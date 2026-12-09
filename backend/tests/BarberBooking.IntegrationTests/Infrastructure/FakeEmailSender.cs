using System.Collections.Concurrent;
using BarberBooking.Application.Common.Emails;

namespace BarberBooking.IntegrationTests.Infrastructure;

/// <summary>Replaces SMTP in the tests: records what would have been sent, or fails on request.</summary>
public sealed class FakeEmailSender : IEmailSender
{
    private readonly ConcurrentQueue<OutgoingEmail> _sent = new();

    public IReadOnlyList<OutgoingEmail> Sent => _sent.ToArray();

    /// <summary>Return an exception to make that email fail; null = send it.</summary>
    public Func<OutgoingEmail, Exception?> FailWith { get; set; } = _ => null;

    public Task SendAsync(OutgoingEmail email, CancellationToken cancellationToken = default)
    {
        if (FailWith(email) is { } exception)
            throw exception;
        _sent.Enqueue(email);
        return Task.CompletedTask;
    }

    public void Reset()
    {
        _sent.Clear();
        FailWith = _ => null;
    }
}
