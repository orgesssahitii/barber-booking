using BarberBooking.Application.Common.Emails;
using Microsoft.AspNetCore.Components;

namespace BarberBooking.Web.Emails;

public sealed record RenderedEmail(string Subject, string HtmlBody, string TextBody);

/// <summary>Turns one kind of <see cref="IEmailModel"/> into subject + HTML + text.</summary>
public interface IEmailTemplate
{
    Type ModelType { get; }
    Task<RenderedEmail> RenderAsync(IEmailModel model, EmailContext email, EmailRenderer renderer);
}

/// <summary>
/// Base for templates: <typeparamref name="TBody"/> is the Razor component for the HTML (parameters
/// "Model" and "Email"), <see cref="WriteText"/> writes the plain-text version; the shop footer is added
/// to both automatically.
/// </summary>
public abstract class EmailTemplate<TModel, TBody> : IEmailTemplate
    where TModel : IEmailModel
    where TBody : IComponent
{
    public Type ModelType => typeof(TModel);

    protected abstract string Subject(TModel model, EmailContext email);

    protected abstract void WriteText(TModel model, EmailContext email, PlainTextWriter text);

    public async Task<RenderedEmail> RenderAsync(IEmailModel model, EmailContext email, EmailRenderer renderer)
    {
        var typed = (TModel)model;
        var html = await renderer.RenderAsync<TBody>(new Dictionary<string, object?>
        {
            ["Model"] = typed,
            ["Email"] = email
        });

        var text = new PlainTextWriter();
        WriteText(typed, email, text);
        text.Footer(email);

        return new RenderedEmail(Subject(typed, email), html, text.ToString());
    }
}
