using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace BarberBooking.Web.Emails;

/// <summary>
/// Renders a Razor component to an HTML string with ASP.NET Core's HtmlRenderer (.NET 8+). Chosen over
/// MVC views rendered to string, which need a fake HttpContext/ActionContext and so do not fit the
/// background reminder job, and over a hand-made template language: components are compiled (typos fail
/// the build), typed (each template gets its model), HTML-encode every value by default, and can be split
/// into small shared pieces (layout, button, detail row). One renderer per scope.
/// </summary>
public sealed class EmailRenderer(IServiceProvider services, ILoggerFactory loggerFactory) : IAsyncDisposable
{
    private HtmlRenderer? _renderer;

    public async Task<string> RenderAsync<TComponent>(IDictionary<string, object?> parameters) where TComponent : IComponent
    {
        var renderer = _renderer ??= new HtmlRenderer(services, loggerFactory);
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var output = await renderer.RenderComponentAsync<TComponent>(ParameterView.FromDictionary(parameters));
            return output.ToHtmlString();
        });

        // Components cannot write a doctype; mail clients render more predictably with one.
        return "<!DOCTYPE html>\n" + html;
    }

    public ValueTask DisposeAsync() => _renderer?.DisposeAsync() ?? ValueTask.CompletedTask;
}
