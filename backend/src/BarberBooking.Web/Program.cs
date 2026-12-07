using System.Text.Json.Serialization;
using BarberBooking.Application;
using BarberBooking.Infrastructure;
using BarberBooking.Web.Api;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllersWithViews();

// API: errors as ProblemDetails (RFC 9457), enums as text ("Monday" instead of 1).
builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
// A malformed query value (e.g. serviceId=abc) becomes a plain 400, which UseStatusCodePages turns into
// ProblemDetails, instead of an exception page in Development.
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);
builder.Services.AddOpenApi();

var connectionString = builder.Configuration.GetConnectionString("BarberBooking")
    ?? throw new InvalidOperationException("Connection string 'BarberBooking' is not configured.");
builder.Services.AddApplication();
builder.Services.AddInfrastructure(connectionString);

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

// Only for /api: bodyless error responses (400/404/405...) get a ProblemDetails body, and outside
// Development unhandled exceptions return ProblemDetails instead of the HTML error page.
app.UseWhen(context => context.Request.Path.StartsWithSegments("/api"), api =>
{
    if (!app.Environment.IsDevelopment())
        api.UseExceptionHandler();
    api.UseStatusCodePages();
});

if (app.Environment.IsDevelopment())
{
    // OpenAPI document at /openapi/v1.json and Swagger UI at /swagger (Development only).
    app.MapOpenApi();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "BarberBooking API v1"));
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthorization();

app.MapStaticAssets();

app.MapPublicApi();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();


app.Run();
