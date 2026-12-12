using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BarberBooking.Application.Media;
using BarberBooking.Domain.Enums;
using BarberBooking.IntegrationTests.Calendar;
using BarberBooking.IntegrationTests.Infrastructure;
using BarberBooking.Tests.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BarberBooking.IntegrationTests.Media;

public class GalleryTests(DatabaseFixture fixture) : StaffApiTest(fixture)
{
    private const string Gallery = "/api/staff/settings/gallery";

    private static MultipartFormDataContent Form(byte[] content, string? permission = "true", string? departmentId = null)
    {
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        var form = new MultipartFormDataContent { { file, "file", "IMG_2041 Besa Krasniqi.jpg" } };
        if (permission is not null)
            form.Add(new StringContent(permission), "peoplePermission");
        if (departmentId is not null)
            form.Add(new StringContent(departmentId), "departmentId");
        return form;
    }

    private static async Task<JsonElement> UploadAsync(StaffSession session, int? departmentId = null)
    {
        var response = await session.SendFormAsync(Gallery, Form(TestImages.Jpeg(1200, 1500), departmentId: departmentId?.ToString()));
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return await JsonAsync(response);
    }

    private static Task<HttpResponseMessage> UpdateAsync(StaffSession session, int id, object body) =>
        session.SendJsonAsync(HttpMethod.Put, $"{Gallery}/{id}", body);

    private static int Id(JsonElement item) => item.GetProperty("id").GetInt32();

    private Task<int> DepartmentIdAsync(string name) =>
        QueryDbAsync(db => db.Departments.Where(d => d.Name == name).Select(d => d.Id).SingleAsync(Ct));

    private string[] MediaFiles() =>
        Directory.Exists(Fixture.Factory.MediaRoot) ? Directory.GetFiles(Fixture.Factory.MediaRoot, "*", SearchOption.AllDirectories) : [];

    private async Task<string> GetHtmlAsync(string url) => WebUtility.HtmlDecode(await Client.GetStringAsync(url, Ct));

    [Fact]
    public async Task Upload_needs_the_permission_from_the_people_shown()
    {
        await using var session = await LoginAsync(Seed.Arben);

        foreach (var permission in new[] { null, "false", "on", "" })
        {
            var refused = await session.SendFormAsync(Gallery, Form(TestImages.Jpeg(), permission));
            var problem = await AssertProblemAsync(refused, HttpStatusCode.BadRequest, "gallery.permission_required");
            Assert.True(problem.GetProperty("errors").TryGetProperty("peoplePermission", out _));
        }

        Assert.Empty(MediaFiles());
        Assert.Equal(0, await QueryDbAsync(db => db.UploadedImages.CountAsync(Ct)));
        Assert.Equal(6, await QueryDbAsync(db => db.GalleryImages.CountAsync(Ct)));   // the seed's placeholders
    }

    [Fact]
    public async Task New_photo_is_stored_hidden_with_who_uploaded_it_and_when_permission_was_given()
    {
        await using var session = await LoginAsync(Seed.Arben);
        var men = await DepartmentIdAsync("Meshkuj");

        var item = await UploadAsync(session, men);

        Assert.False(item.GetProperty("isPublished").GetBoolean());          // checked by the owner first
        Assert.Equal(7, item.GetProperty("sortOrder").GetInt32());            // after the 6 placeholders
        Assert.Equal(men, item.GetProperty("departmentId").GetInt32());
        var arben = await QueryDbAsync(db => db.Staff.Where(s => s.Id == Seed.Arben).Select(s => s.DisplayName).SingleAsync(Ct));
        Assert.Equal(arben, item.GetProperty("uploadedBy").GetString());
        var now = Fixture.Clock.UtcNow.UtcDateTime;
        Assert.Equal(now, item.GetProperty("peoplePermissionConfirmedUtc").GetDateTime());
        Assert.Contains(" 480w", item.GetProperty("srcset").GetString());
        // The file name the phone gave the photo (a customer's name) is not kept anywhere.
        Assert.DoesNotContain("Besa", item.GetRawText());

        var row = await QueryDbAsync(db => db.GalleryImages.Include(g => g.UploadedImage).SingleAsync(g => g.Id == Id(item), Ct));
        Assert.NotNull(row.CreatedBy);
        Assert.Equal(ImagePurpose.Gallery, row.UploadedImage!.Purpose);
        var entityId = Id(item).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var audit = await QueryDbAsync(db => db.AuditLogs.SingleAsync(a => a.EntityName == "GalleryImage" && a.EntityId == entityId && a.Action == AuditAction.Added, Ct));
        Assert.Equal(row.CreatedBy, audit.UserId);
        Assert.Contains("PeoplePermissionConfirmedUtc", audit.NewValues);

        // Not on the website while hidden.
        Assert.DoesNotContain(item.GetProperty("url").GetString()!, await GetHtmlAsync("/sq/galeria"));
    }

    [Fact]
    public async Task Published_photo_shows_with_srcset_lazy_loading_and_its_caption_as_alt()
    {
        await using var session = await LoginAsync(Seed.Arben);
        var item = await UploadAsync(session);

        var saved = await UpdateAsync(session, Id(item), new { caption = "  Fade i ulët ", captionEn = "Low fade", departmentId = (int?)null, isPublished = true });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.Equal("Fade i ulët", (await JsonAsync(saved)).GetProperty("caption").GetString());

        var srcset = item.GetProperty("srcset").GetString()!;
        var sq = await GetHtmlAsync("/sq/galeria");
        Assert.Contains($"srcset=\"{srcset}\"", sq);
        Assert.Contains("alt=\"Fade i ulët\"", sq);
        Assert.Contains("loading=\"lazy\"", sq);
        Assert.Contains("data-lightbox", sq);
        Assert.Contains("/js/gallery.js", sq);
        Assert.Contains("alt=\"Low fade\"", await GetHtmlAsync("/en/gallery"));

        // Without a caption: a generic description, never an empty alt.
        await UpdateAsync(session, Id(item), new { caption = "", captionEn = "", isPublished = true });
        Assert.Contains($"srcset=\"{srcset}\" sizes=\"(min-width: 1200px) 370px, (min-width: 768px) 33vw, 50vw\" alt=\"Foto nga Olluri Hair\"",
            await GetHtmlAsync("/sq/galeria"));
        Assert.Contains("alt=\"Photo from Olluri Hair\"", await GetHtmlAsync("/en/gallery"));
    }

    [Fact]
    public async Task Order_is_the_owners_and_must_name_every_photo_once()
    {
        await using var session = await LoginAsync(Seed.Arben);
        var item = await UploadAsync(session);
        await UpdateAsync(session, Id(item), new { caption = "E para", isPublished = true });
        var ids = await QueryDbAsync(db => db.GalleryImages.OrderBy(g => g.SortOrder).Select(g => g.Id).ToListAsync(Ct));

        foreach (var wrong in new[] { ids.Skip(1).ToArray(), ids.Append(ids[0]).ToArray(), ids.Take(6).Append(999).ToArray() })
        {
            await AssertProblemAsync(await session.SendJsonAsync(HttpMethod.Put, $"{Gallery}/order", new { ids = wrong }),
                HttpStatusCode.BadRequest, "gallery.order_mismatch");
        }

        int[] newOrder = [Id(item), .. ids.Where(i => i != Id(item)).Reverse()];
        var reordered = await session.SendJsonAsync(HttpMethod.Put, $"{Gallery}/order", new { ids = newOrder });
        Assert.Equal(HttpStatusCode.OK, reordered.StatusCode);
        Assert.Equal(newOrder, (await JsonAsync(reordered)).EnumerateArray().Select(Id).ToArray());

        // The website follows: the new photo first, also on the home page strip.
        // (Department cards above also use gallery photos: look at the gallery strip only.)
        var home = (await GetHtmlAsync("/sq")).Split("data-gallery")[1];
        Assert.True(home.IndexOf("alt=\"E para\"", StringComparison.Ordinal) < home.IndexOf("placeholder-6.svg", StringComparison.Ordinal));
        var gallery = await GetHtmlAsync("/sq/galeria");
        Assert.True(gallery.IndexOf("placeholder-6.svg", StringComparison.Ordinal) < gallery.IndexOf("placeholder-1.svg", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Delete_removes_the_photo_and_its_files()
    {
        await using var session = await LoginAsync(Seed.Arben);
        var item = await UploadAsync(session);
        Assert.NotEmpty(MediaFiles());

        Assert.Equal(HttpStatusCode.NoContent, (await session.SendJsonAsync(HttpMethod.Delete, $"{Gallery}/{Id(item)}")).StatusCode);

        Assert.Empty(MediaFiles());
        Assert.Equal(0, await QueryDbAsync(db => db.UploadedImages.CountAsync(Ct)));
        Assert.Equal(HttpStatusCode.NotFound, (await Client.GetAsync(item.GetProperty("url").GetString(), Ct)).StatusCode);
        await AssertProblemAsync(await session.SendJsonAsync(HttpMethod.Delete, $"{Gallery}/{Id(item)}"), HttpStatusCode.NotFound, "gallery.not_found");

        // A placeholder (static file) can be deleted too.
        var placeholder = await QueryDbAsync(db => db.GalleryImages.Select(g => g.Id).FirstAsync(Ct));
        Assert.Equal(HttpStatusCode.NoContent, (await session.SendJsonAsync(HttpMethod.Delete, $"{Gallery}/{placeholder}")).StatusCode);
        Assert.Equal(5, await QueryDbAsync(db => db.GalleryImages.CountAsync(Ct)));
    }

    [Fact]
    public async Task Visitors_can_filter_by_department()
    {
        var men = await DepartmentIdAsync("Meshkuj");
        var html = await GetHtmlAsync($"/en/gallery?department={men}");

        Assert.Contains("aria-label=\"Show photos\"", html);
        Assert.Contains($"href=\"/en/gallery?department={men}\"\n                           aria-current=\"page\"", html.Replace("\r\n", "\n"));
        Assert.Contains("placeholder-1.svg", html);     // Men
        Assert.DoesNotContain("placeholder-4.svg", html); // Women

        // Unknown department: everything.
        var all = await GetHtmlAsync("/en/gallery?department=999");
        Assert.Contains("placeholder-4.svg", all);
        Assert.Contains("rel=\"canonical\" href=\"http://localhost/en/gallery\"", all);
    }

    [Fact]
    public async Task Department_and_caption_are_checked()
    {
        await using var session = await LoginAsync(Seed.Arben);
        var other = await TestData.AddSecondShopAsync(Fixture);
        var foreignDepartment = await QueryDbAsync(db => db.Departments.Select(d => d.Id).FirstAsync(Ct), other.ShopId);

        await AssertProblemAsync(await session.SendFormAsync(Gallery, Form(TestImages.Jpeg(), departmentId: foreignDepartment.ToString())),
            HttpStatusCode.BadRequest, "gallery.unknown_department");
        await AssertProblemAsync(await session.SendFormAsync(Gallery, Form(TestImages.Jpeg(), departmentId: "-1")),
            HttpStatusCode.BadRequest, "gallery.unknown_department");

        var item = await UploadAsync(session);
        await AssertProblemAsync(await UpdateAsync(session, Id(item), new { caption = new string('a', 301), isPublished = true }),
            HttpStatusCode.BadRequest, "gallery.invalid");
        await AssertProblemAsync(await UpdateAsync(session, Id(item), new { departmentId = foreignDepartment, isPublished = true }),
            HttpStatusCode.BadRequest, "gallery.unknown_department");

        // Another shop's photo is invisible.
        var foreignPhoto = await QueryDbAsync(db => db.GalleryImages.Select(g => g.Id).FirstAsync(Ct), other.ShopId);
        await AssertProblemAsync(await UpdateAsync(session, foreignPhoto, new { caption = "x", isPublished = true }), HttpStatusCode.NotFound, "gallery.not_found");
        await AssertProblemAsync(await session.SendJsonAsync(HttpMethod.Delete, $"{Gallery}/{foreignPhoto}"), HttpStatusCode.NotFound, "gallery.not_found");
    }

    [Fact]
    public async Task Gallery_uploads_are_never_cleaned_up_as_unused()
    {
        await using var session = await LoginAsync(Seed.Arben);
        var item = await UploadAsync(session);
        Fixture.Clock.UtcNow += TimeSpan.FromDays(3);

        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<UnusedImageCleanup>().RunAsync(Ct));
        Assert.NotEmpty(MediaFiles());

        var imageId = await QueryDbAsync(db => db.GalleryImages.Where(g => g.Id == Id(item)).Select(g => g.UploadedImageId!.Value).SingleAsync(Ct));
        await using var nextDay = StaffSession.Create(Fixture);
        await nextDay.LoginAsync($"staff{Seed.Arben}@example.test");
        await AssertProblemAsync(await nextDay.SendJsonAsync(HttpMethod.Delete, $"/api/staff/settings/images/{imageId}"),
            HttpStatusCode.Conflict, "image.in_use");
    }

    [Theory]
    [InlineData(Seed.Driton)]
    [InlineData(Seed.Vjosa)]
    public async Task Only_the_owner_manages_the_gallery(int staffId)
    {
        await using var session = await LoginAsync(staffId);
        Assert.Equal(HttpStatusCode.Forbidden, (await session.Client.GetAsync(Gallery, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await session.SendFormAsync(Gallery, Form(TestImages.Jpeg()))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await session.SendJsonAsync(HttpMethod.Put, $"{Gallery}/order", new { ids = Array.Empty<int>() })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await session.SendJsonAsync(HttpMethod.Delete, $"{Gallery}/1")).StatusCode);
        Assert.Empty(MediaFiles());
    }

    [Fact]
    public async Task Owner_sees_every_photo_in_order()
    {
        await using var session = await LoginAsync(Seed.Arben);
        var item = await UploadAsync(session);

        var list = await session.Client.GetFromJsonAsync<JsonElement>(Gallery, Ct);
        var entries = list.EnumerateArray().ToList();
        Assert.Equal(7, entries.Count);
        Assert.Equal("/images/gallery/placeholder-1.svg", entries[0].GetProperty("url").GetString());
        Assert.Equal("", entries[0].GetProperty("srcset").GetString());
        Assert.Equal(Id(item), Id(entries[^1]));
    }
}
