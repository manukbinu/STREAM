using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using CompanyERP.Administration.Tests.Support;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// <c>GET /api/v1/public/media/{id}</c>: the pictures of the sign-in page, for people who have not signed in. The bytes exactly as they were stored, as the type found by reading them, with
/// the headers that make a file that is not quite what it should be unable to do anything, and a day of caching. Real files through the real service and the real gateway.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class PublicMediaTests(PlatformFixture platform)
{
    private static string Path(long id) => $"/api/v1/public/media/{id.ToString(CultureInfo.InvariantCulture)}";

    private async Task<JsonElement> UploadAsync(AdminPerson person, byte[] file, string purpose = "login-logo", string fileName = "logo.png")
    {
        using var response = await SettingsKit.UploadAsync(platform, person, file, purpose, fileName);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    [Fact]
    public async Task Anybody_gets_the_bytes_exactly_as_they_were_uploaded_as_the_type_found_by_reading_them_with_the_headers_that_stop_them_doing_anything_else()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var jpeg = ImageSamples.Jpeg();

        try
        {
            var media = await UploadAsync(administrator, jpeg, "login-background", "photo.png");
            using var client = platform.Administration.CreateClient();

            using var response = await client.GetAsync(Path(media.Id()), Ct);

            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await response.Content.ReadAsByteArrayAsync(Ct)).ShouldBe(jpeg);
            response.Content.Headers.ContentType!.ToString().ShouldBe("image/jpeg", "what the bytes are, and not what the client called the file");
            response.Content.Headers.ContentLength.ShouldBe(jpeg.Length);
            response.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);
            response.Content.Headers.ContentDisposition!.DispositionType.ShouldBe("inline");
            response.Content.Headers.ContentDisposition.FileName.ShouldBeNull("it is a picture to show, not a download: no name is offered");
            response.Headers.GetValues("Content-Security-Policy").ShouldBe(["default-src 'none'"]);
            response.Headers.GetValues("Cache-Control").ShouldBe(["public, max-age=86400"]);
            response.Headers.CacheControl!.Public.ShouldBeTrue();
            response.Headers.CacheControl.MaxAge.ShouldBe(TimeSpan.FromDays(1));
            response.Headers.CacheControl.NoStore.ShouldBeFalse();
            response.Headers.Contains("Set-Cookie").ShouldBeFalse();
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    [Theory]
    [InlineData("png", "image/png")]
    [InlineData("jpeg", "image/jpeg")]
    [InlineData("webp", "image/webp")]
    public async Task Each_kind_is_served_as_itself(string kind, string type)
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var file = kind switch { "png" => ImageSamples.Png(), "jpeg" => ImageSamples.Jpeg(), _ => ImageSamples.WebPLossless() };

        try
        {
            var media = await UploadAsync(administrator, file);
            using var client = platform.Administration.CreateClient();

            using var response = await client.GetAsync(Path(media.Id()), Ct);

            response.Content.Headers.ContentType!.MediaType.ShouldBe(type);
            (await response.Content.ReadAsByteArrayAsync(Ct)).ShouldBe(file);
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    [Fact]
    public async Task The_entity_tag_is_the_checksum_of_the_bytes_and_a_browser_that_has_the_picture_is_told_it_is_not_modified()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var png = ImageSamples.Png();

        try
        {
            var media = await UploadAsync(administrator, png);
            using var client = platform.Administration.CreateClient();

            using var first = await client.GetAsync(Path(media.Id()), Ct);
            var tag = first.Headers.ETag!;
            tag.IsWeak.ShouldBeFalse();
            tag.Tag.ShouldBe($"\"{Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(png))}\"");

            using var request = new HttpRequestMessage(HttpMethod.Get, Path(media.Id()));
            request.Headers.IfNoneMatch.Add(tag);
            using var again = await client.SendAsync(request, Ct);

            again.StatusCode.ShouldBe(HttpStatusCode.NotModified);
            (await again.Content.ReadAsByteArrayAsync(Ct)).ShouldBeEmpty();
            again.Headers.GetValues("Cache-Control").ShouldBe(["public, max-age=86400"]);
            again.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);

            using var other = new HttpRequestMessage(HttpMethod.Get, Path(media.Id()));
            other.Headers.IfNoneMatch.Add(new EntityTagHeaderValue("\"something-else\""));
            using var changed = await client.SendAsync(other, Ct);
            changed.StatusCode.ShouldBe(HttpStatusCode.OK);
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    [Fact]
    public async Task A_picture_is_not_served_in_pieces_a_request_for_a_range_is_answered_with_the_whole_of_it()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var png = ImageSamples.Png();

        try
        {
            var media = await UploadAsync(administrator, png);
            using var client = platform.Administration.CreateClient();
            using var request = new HttpRequestMessage(HttpMethod.Get, Path(media.Id()));
            request.Headers.Range = new RangeHeaderValue(0, 10);

            using var response = await client.SendAsync(request, Ct);

            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await response.Content.ReadAsByteArrayAsync(Ct)).ShouldBe(png);
            response.Headers.AcceptRanges.ShouldBeEmpty();
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    [Fact]
    public async Task It_needs_no_sign_in_and_a_token_that_is_stale_or_invalid_does_not_get_in_the_way_of_a_page_that_is_shown_before_signing_in()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);

        try
        {
            var media = await UploadAsync(administrator, ImageSamples.Png());
            using var client = platform.Administration.CreateClient();
            using var request = new HttpRequestMessage(HttpMethod.Get, Path(media.Id()));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "an.expired.token");

            using var response = await client.SendAsync(request, Ct);

            response.StatusCode.ShouldBe(HttpStatusCode.OK);
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    [Fact]
    public async Task It_does_not_look_at_the_working_context_so_a_company_that_is_gone_does_not_matter_to_a_page_shown_before_signing_in()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);

        try
        {
            var media = await UploadAsync(administrator, ImageSamples.Png());
            using var client = platform.Administration.CreateClient();
            using var request = new HttpRequestMessage(HttpMethod.Get, Path(media.Id()));
            request.Headers.Add("X-Company-Id", "987654321");

            using var response = await client.SendAsync(request, Ct);

            response.StatusCode.ShouldBe(HttpStatusCode.OK);
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    [Fact]
    public async Task A_picture_that_was_never_there_or_has_been_replaced_or_taken_off_is_a_404_in_the_standard_form_and_never_cached()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);

        try
        {
            var replaced = await UploadAsync(administrator, ImageSamples.Png());
            await UploadAsync(administrator, ImageSamples.Jpeg());
            using var client = platform.Administration.CreateClient();

            foreach (var id in new[] { replaced.Id(), 987654321L, 1L, long.MaxValue })
            {
                using var response = await client.GetAsync(Path(id), Ct);

                await response.ProblemAsync(HttpStatusCode.NotFound, "media.not_found");
                response.Headers.CacheControl!.NoStore.ShouldBeTrue("a failure is never cacheable");
            }
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("1.5")]
    [InlineData("-1")]
    [InlineData("../settings/media")]
    public async Task An_address_that_is_not_the_id_of_a_picture_is_a_404_of_the_platform(string id)
    {
        using var client = platform.Administration.CreateClient();

        using var response = await client.GetAsync($"/api/v1/public/media/{Uri.EscapeDataString(id)}", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
    }

    [Fact]
    public async Task Only_a_get_is_answered_nobody_uploads_or_deletes_through_the_public_address()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);

        try
        {
            var media = await UploadAsync(administrator, ImageSamples.Png());
            using var client = platform.Administration.CreateClient();

            foreach (var method in new[] { HttpMethod.Post, HttpMethod.Put, HttpMethod.Delete, HttpMethod.Patch })
            {
                using var response = await client.SendAsync(new HttpRequestMessage(method, Path(media.Id())), Ct);
                ((int)response.StatusCode).ShouldBeInRange(400, 499, method.Method);
            }

            using var still = await client.GetAsync(Path(media.Id()), Ct);
            still.StatusCode.ShouldBe(HttpStatusCode.OK);
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    [Fact]
    public async Task Through_the_gateway_the_same_bytes_with_the_same_headers_and_the_same_day_of_caching()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var png = ImageSamples.Png();

        try
        {
            var media = await UploadAsync(administrator, png);
            using var client = platform.Gateway.CreateClient();

            using var response = await client.GetAsync(Path(media.Id()), Ct);

            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await response.Content.ReadAsByteArrayAsync(Ct)).ShouldBe(png);
            response.Content.Headers.ContentType!.MediaType.ShouldBe("image/png");
            response.Headers.GetValues("Cache-Control").ShouldBe(["public, max-age=86400"]);
            response.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);
            response.Headers.GetValues("Content-Security-Policy").ShouldBe(["default-src 'none'"]);
            response.Content.Headers.ContentDisposition!.DispositionType.ShouldBe("inline");

            using var missing = await client.GetAsync(Path(987654321), Ct);
            await missing.ProblemAsync(HttpStatusCode.NotFound, "media.not_found");
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    [Fact]
    public async Task What_the_branding_says_is_an_address_that_serves_the_picture_to_a_browser_that_has_not_signed_in()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var webp = ImageSamples.WebPLossy();

        try
        {
            await UploadAsync(administrator, webp, "login-background", "bg.webp");
            using var client = platform.Gateway.CreateClient();

            var branding = await (await client.GetAsync(SettingsKit.BrandingUrl, Ct)).ReadJsonAsync();
            var url = branding.GetProperty("loginPage").StringProperty("backgroundUrl")!;

            url.ShouldStartWith("/api/v1/public/media/");
            using var picture = await client.GetAsync(url, Ct);
            (await picture.Content.ReadAsByteArrayAsync(Ct)).ShouldBe(webp);
            branding.GetProperty("loginPage").GetProperty("logoUrl").ValueKind.ShouldBe(JsonValueKind.Null);
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }
}
