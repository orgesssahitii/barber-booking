using BarberBooking.Web.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace BarberBooking.IntegrationTests.Diagnostics;

/// <summary>No database needed: the middleware on its own.</summary>
public class ClientAbortMiddlewareTests
{
    private static Task Throwing(HttpContext _) => throw new InvalidOperationException("Operation cancelled by user.");

    [Fact]
    public async Task A_request_the_client_cancelled_is_answered_quietly()
    {
        using var aborted = new CancellationTokenSource();
        await aborted.CancelAsync();
        var context = new DefaultHttpContext { RequestAborted = aborted.Token };
        var middleware = new ClientAbortMiddleware(Throwing, NullLogger<ClientAbortMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        Assert.Equal(ClientAbortMiddleware.ClientClosedRequest, context.Response.StatusCode);
    }

    [Fact]
    public async Task Other_errors_still_go_up()
    {
        var context = new DefaultHttpContext();
        var middleware = new ClientAbortMiddleware(Throwing, NullLogger<ClientAbortMiddleware>.Instance);

        await Assert.ThrowsAsync<InvalidOperationException>(() => middleware.InvokeAsync(context));
    }
}
