using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using CompanyERP.Administration.Tests.Support;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// <c>POST /api/v1/settings/media</c>: putting a picture on the sign-in page. Who may, what a file may be (decided by reading its bytes, never by its name or the type the client declared), how large
/// it and its picture may be, what is kept and where, what a replacement removes, and what a disk that cannot be written to makes of it. Real files, real hostile ones, a real disk, the real database.
/// The sign-in page is one for the whole test database, so every test puts it back to nothing.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class MediaUploadTests(PlatformFixture platform)
{
    private static async Task<JsonElement> OkAsync(HttpResponseMessage response, HttpStatusCode status = HttpStatusCode.OK)
    {
        using (response)
        {
            response.StatusCode.ShouldBe(status, await response.Content.ReadAsStringAsync(Ct));
            return await response.ReadJsonAsync();
        }
    }

    private async Task<JsonElement> UploadAsync(AdminPerson person, byte[] file, string purpose = "login-logo", string fileName = "logo.png", string declaredType = "image/png", bool throughTheGateway = false) =>
        await OkAsync(await SettingsKit.UploadAsync(platform, person, file, purpose, fileName, declaredType, throughTheGateway), HttpStatusCode.Created);

    /// <summary>The upload is refused with this code, against the field <c>file</c>, and nothing at all has changed: no file on the disk, no row, nothing on the page.</summary>
    private async Task<JsonElement> RefusedAsync(AdminPerson person, byte[] file, string code, string purpose = "login-logo", string fileName = "logo.png", string declaredType = "image/png", string field = "file")
    {
        var filesBefore = SettingsKit.FilesIn(platform);
        const string Mine = "SELECT count(*) FROM administration.media_assets WHERE created_by = @user";
        var rowsBefore = (await AdminDb.RowsAsync(Mine, ("user", person.UserId)))[0][0];

        using var response = await SettingsKit.UploadAsync(platform, person, file, purpose, fileName, declaredType);

        var problem = await response.ProblemAsync(HttpStatusCode.BadRequest, code);
        problem.FieldsOf().ShouldBe([field]);
        problem.FieldErrors(field).Single().ShouldNotBeNullOrWhiteSpace();
        SettingsKit.FilesIn(platform).ShouldBe(filesBefore, "a refused file leaves nothing on the disk");
        (await AdminDb.RowsAsync(Mine, ("user", person.UserId)))[0][0].ShouldBe(rowsBefore, "and nothing in the database");
        return problem;
    }

    private static async Task<Dictionary<string, string>> AssetRowAsync(long id)
    {
        var rows = await AdminDb.RowsAsync(
            "SELECT purpose, file_name, content_type, size_bytes::text, checksum, width::text, height::text, storage_path, is_deleted::text, created_by::text FROM administration.media_assets WHERE id = @id",
            ("id", id));
        string[] names = ["purpose", "file_name", "content_type", "size_bytes", "checksum", "width", "height", "storage_path", "is_deleted", "created_by"];
        return names.Zip(rows.Single()).ToDictionary(pair => pair.First, pair => pair.Second);
    }

    private string PathOf(Dictionary<string, string> row) => Path.Combine(platform.MediaFolder, row["storage_path"]);

    private static string Sha256(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    // ---- who may ask --------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Without_signing_in_it_is_a_401_and_nothing_is_kept()
    {
        using var client = platform.Administration.CreateClient();
        var filesBefore = SettingsKit.FilesIn(platform);

        using var response = await client.PostAsync(SettingsKit.MediaUrl, SettingsKit.Upload(ImageSamples.Png()), Ct);

        await response.ProblemAsync(HttpStatusCode.Unauthorized, "auth.unauthenticated");
        SettingsKit.FilesIn(platform).ShouldBe(filesBefore);
    }

    [Fact]
    public async Task Only_a_person_who_may_edit_the_login_page_may_upload_and_nothing_else_is_enough()
    {
        var filesBefore = SettingsKit.FilesIn(platform);
        AdminPerson[] refused =
        [
            await SettingsKit.EveryoneAsync(platform),
            await AdminPerson.CreateAsync(platform, PermissionCodes.Settings.LoginPage.View),
            await AdminPerson.CreateAsync(platform, PermissionCodes.Settings.OrganizationDefaults.View, PermissionCodes.Settings.OrganizationDefaults.Edit),
        ];

        foreach (var person in refused)
        {
            using var response = await SettingsKit.UploadAsync(platform, person, ImageSamples.Png());
            await response.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
        }

        SettingsKit.FilesIn(platform).ShouldBe(filesBefore, "the file of a person who may not is not even looked at");
    }

    [Fact]
    public async Task While_a_password_change_is_still_required_nothing_is_allowed_whatever_the_permission()
    {
        var administrator = (await SettingsKit.AdministratorAsync(platform)).MustChangePassword();

        using var response = await SettingsKit.UploadAsync(platform, administrator, ImageSamples.Png());

        await response.ProblemAsync(HttpStatusCode.Forbidden, "auth.password_change_required");
    }

    // ---- a good file ---------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_PNG_is_kept_exactly_as_it_came_under_a_random_name_and_the_page_has_it()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var png = ImageSamples.Png();

        try
        {
            using var response = await SettingsKit.UploadAsync(platform, administrator, png, "login-logo", "Acme Logo.png");

            response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
            var media = await response.ReadJsonAsync();
            media.PropertyNames().ShouldBe(["id", "purpose", "fileName", "contentType", "size", "width", "height", "url"]);
            (media.StringProperty("purpose"), media.StringProperty("fileName"), media.StringProperty("contentType")).ShouldBe(("login-logo", "Acme Logo.png", "image/png"));
            (media.GetProperty("size").GetInt64(), media.GetProperty("width").GetInt32(), media.GetProperty("height").GetInt32()).ShouldBe((png.Length, 16, 8));
            media.StringProperty("url").ShouldBe($"/api/v1/public/media/{media.Id()}");
            response.Headers.Location!.ToString().ShouldBe(media.StringProperty("url"));

            // The row: what the file is, found out by reading it, and where it is.
            var row = await AssetRowAsync(media.Id());
            (row["purpose"], row["file_name"], row["content_type"], row["size_bytes"], row["width"], row["height"], row["is_deleted"]).ShouldBe(
                ("login-logo", "Acme Logo.png", "image/png", png.Length.ToString(CultureInfo.InvariantCulture), "16", "8", "false"));
            row["checksum"].ShouldBe(Sha256(png));
            row["created_by"].ShouldBe(administrator.UserId.ToString(CultureInfo.InvariantCulture));

            // The file: under a random name of 32 hexadecimal digits, in the media folder, with exactly the bytes that were uploaded, and readable by the service's own user only.
            row["storage_path"].Length.ShouldBe(32);
            row["storage_path"].ShouldAllBe(character => char.IsAsciiHexDigitLower(character) || char.IsAsciiDigit(character));
            row["storage_path"].ShouldNotContain("logo", Case.Insensitive, "the name the client gave is never part of where the file is");
            File.ReadAllBytes(PathOf(row)).ShouldBe(png);
            if (!OperatingSystem.IsWindows())
            {
                File.GetUnixFileMode(PathOf(row)).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }

            // The page has it, and so does what anybody is told.
            var page = await OkAsync(await administrator.GetAsync(SettingsKit.LoginPageUrl));
            page.GetProperty("logoAssetId").GetInt64().ShouldBe(media.Id());
            page.GetProperty("logo").GetRawText().ShouldBe(media.GetRawText());
            page.GetProperty("background").ValueKind.ShouldBe(JsonValueKind.Null);

            using var client = platform.Administration.CreateClient();
            var branding = await OkAsync(await client.GetAsync(SettingsKit.BrandingUrl, Ct));
            branding.GetProperty("loginPage").StringProperty("logoUrl").ShouldBe(media.StringProperty("url"));
            branding.StringProperty("logoUrl").ShouldBe(media.StringProperty("url"));
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    [Fact]
    public async Task The_media_folder_is_made_when_it_is_not_there_and_is_reachable_by_the_services_own_user_only()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        if (Directory.Exists(platform.MediaFolder))
        {
            Directory.Delete(platform.MediaFolder, recursive: true);
        }

        try
        {
            var media = await UploadAsync(administrator, ImageSamples.Png());

            File.Exists(PathOf(await AssetRowAsync(media.Id()))).ShouldBeTrue();
            if (!OperatingSystem.IsWindows())
            {
                File.GetUnixFileMode(platform.MediaFolder).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    [Fact]
    public async Task Every_kind_of_picture_is_accepted_as_a_logo_and_as_a_background_with_the_size_its_header_says()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        (string Name, byte[] File, string Type, int Width, int Height)[] pictures =
        [
            ("png", ImageSamples.Png(), "image/png", 16, 8),
            ("jpeg", ImageSamples.Jpeg(), "image/jpeg", 16, 8),
            ("webp lossy", ImageSamples.WebPLossy(), "image/webp", 1, 1),
            ("webp lossless", ImageSamples.WebPLossless(), "image/webp", 1, 1),
            ("webp extended", ImageSamples.WebPExtended(), "image/webp", 1, 1),
        ];

        try
        {
            foreach (var picture in pictures)
            {
                foreach (var purpose in new[] { "login-logo", "login-background" })
                {
                    var media = await UploadAsync(administrator, picture.File, purpose, "picture", declaredType: "application/octet-stream");

                    (media.StringProperty("contentType"), media.GetProperty("width").GetInt32(), media.GetProperty("height").GetInt32(), media.StringProperty("purpose")).ShouldBe(
                        (picture.Type, picture.Width, picture.Height, purpose), picture.Name);
                }
            }
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    [Fact]
    public async Task What_the_file_is_is_decided_by_its_bytes_whatever_the_client_called_it_or_said_it_was()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);

        try
        {
            // A JPEG that says it is a GIF and is called an executable, a WebP that says it is HTML, a PNG with nothing but dots for a name.
            (await UploadAsync(administrator, ImageSamples.Jpeg(), "login-logo", "setup.exe", "image/gif")).StringProperty("contentType").ShouldBe("image/jpeg");
            (await UploadAsync(administrator, ImageSamples.WebPLossy(), "login-logo", "page.html", "text/html")).StringProperty("contentType").ShouldBe("image/webp");
            (await UploadAsync(administrator, ImageSamples.Png(), "login-logo", "...", "application/x-msdownload")).StringProperty("fileName").ShouldBe("image", "a file with no usable name is shown as 'image'");
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    [Theory]
    [InlineData("../../../etc/passwd.png", "passwd.png")]
    [InlineData("..\\..\\windows\\system32\\evil.png", "evil.png")]
    [InlineData("<img src=x onerror=alert(1)>.png", "_img src=x onerror=alert(1)_.png")]
    [InlineData("tab\there.png", "tabhere.png")]
    public async Task The_name_the_client_gave_is_kept_only_to_show_and_is_made_safe_to_show(string clientName, string shown)
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);

        try
        {
            var media = await UploadAsync(administrator, ImageSamples.Png(), fileName: clientName);

            media.StringProperty("fileName").ShouldBe(shown);
            var row = await AssetRowAsync(media.Id());
            File.Exists(PathOf(row)).ShouldBeTrue();
            Path.GetFullPath(PathOf(row)).ShouldStartWith(Path.GetFullPath(platform.MediaFolder), customMessage: "whatever the name, the file is inside the folder");
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    // ---- size ----------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_logo_may_weigh_five_mebibytes_and_not_a_byte_more()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);

        try
        {
            var exact = await UploadAsync(administrator, ImageSamples.PngOfExactSize(8, 8, 5_242_880));
            exact.GetProperty("size").GetInt64().ShouldBe(5_242_880);

            var problem = await RefusedAsync(administrator, ImageSamples.PngOfExactSize(8, 8, 5_242_881), "media.too_large");
            problem.FieldErrors("file").ShouldBe(["The file is 5 MB. A login logo can be at most 5 MB."]);
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    [Fact]
    public async Task A_background_may_weigh_five_mebibytes_and_not_a_byte_more()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);

        try
        {
            (await UploadAsync(administrator, ImageSamples.PngOfExactSize(8, 8, 5_242_880), "login-background")).GetProperty("size").GetInt64().ShouldBe(5_242_880);

            await RefusedAsync(administrator, ImageSamples.PngOfExactSize(8, 8, 5_242_881), "media.too_large", "login-background");
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    [Fact]
    public async Task A_body_larger_than_the_whole_form_may_be_is_refused_whatever_stops_it_and_nothing_is_kept()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var enormous = ImageSamples.Concat(ImageSamples.Png(), new byte[7 * 1024 * 1024]);

        using var response = await SettingsKit.UploadAsync(platform, administrator, enormous, "login-background");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync(Ct));
        (await response.ProblemAsync(HttpStatusCode.BadRequest)).FieldsOf().ShouldBe(["file"]);
    }

    // ---- pixels ------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_logo_may_have_2048_pixels_a_side_and_not_one_more_and_a_background_4096()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);

        try
        {
            (await UploadAsync(administrator, ImageSamples.PngOf(2048, 2048))).GetProperty("width").GetInt32().ShouldBe(2048);
            var wide = await RefusedAsync(administrator, ImageSamples.PngOf(2049, 1), "media.dimensions_too_large");
            wide.FieldErrors("file").ShouldBe(["The image is 2049 x 1 pixels. A login logo can be at most 2048 pixels on a side."]);
            await RefusedAsync(administrator, ImageSamples.PngOf(1, 2049), "media.dimensions_too_large");

            (await UploadAsync(administrator, ImageSamples.PngOf(4096, 4096), "login-background")).GetProperty("height").GetInt32().ShouldBe(4096);
            await RefusedAsync(administrator, ImageSamples.PngOf(4097, 10), "media.dimensions_too_large", "login-background");

            // 3000 pixels is too many for a logo and fine for a background.
            await RefusedAsync(administrator, ImageSamples.PngOf(3000, 3000), "media.dimensions_too_large", "login-logo");
            (await UploadAsync(administrator, ImageSamples.PngOf(3000, 3000), "login-background")).GetProperty("width").GetInt32().ShouldBe(3000);
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    [Fact]
    public async Task A_small_file_whose_header_announces_a_gigantic_picture_a_decompression_bomb_is_refused_before_anything_could_decode_it()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var bytes = (byte[])ImageSamples.WebPLossless().Clone();
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(21), 0x3FFF | (0x3FFFu << 14));

        foreach (var (name, bomb) in new (string, byte[])[]
        {
            ("png 65535 x 65535", ImageSamples.PngOf(65535, 65535)),
            ("png 2^31-1 x 2^31-1", ImageSamples.PngOf(int.MaxValue, int.MaxValue)),
            ("jpeg 65535 x 65535", ImageSamples.JpegWithSize(ImageSamples.Jpeg(), 65535, 65535)),
            ("webp 16384 x 16384", bytes),
        })
        {
            bomb.Length.ShouldBeLessThan(2000, $"{name} is a few hundred bytes that announce a picture of gigapixels");
            await RefusedAsync(administrator, bomb, "media.dimensions_too_large", "login-background");
            await RefusedAsync(administrator, bomb, "media.dimensions_too_large", "login-logo");
        }
    }

    // ---- what is not a picture ----------------------------------------------------------------------------------------------------------------

    public static TheoryData<string> HostileFiles =>
    [
        "a text file named logo.png",
        "html named logo.png",
        "svg with a script",
        "gif named logo.png",
        "pdf",
        "zip",
        "shell script",
        "empty",
        "truncated png",
        "truncated jpeg",
        "truncated webp",
        "png with a bad checksum",
        "png signature then a page",
        "jpeg start then a page",
        "webp header then a page",
        "png with no end",
        "animated png",
        "animated webp",
        "jpeg with arithmetic coding",
        "gif that is also a script",
    ];

    private static (byte[] File, string Code) Hostile(string name) => name switch
    {
        "a text file named logo.png" => (ImageSamples.Text("I am a text file somebody renamed to logo.png."), "media.unsupported_type"),
        "html named logo.png" => (ImageSamples.Text("<html><body><script>alert(document.cookie)</script></body></html>"), "media.unsupported_type"),
        "svg with a script" => (ImageSamples.SvgWithScript(), "media.unsupported_type"),
        "gif named logo.png" => (ImageSamples.Gif(), "media.unsupported_type"),
        "pdf" => (ImageSamples.Text("%PDF-1.7\n1 0 obj\n<< /Type /Catalog >>\nendobj\n"), "media.unsupported_type"),
        "zip" => (ImageSamples.Concat([0x50, 0x4B, 0x03, 0x04], new byte[64]), "media.unsupported_type"),
        "shell script" => (ImageSamples.Text("#!/bin/sh\nrm -rf /\n"), "media.unsupported_type"),
        "empty" => ([], "media.empty"),
        "truncated png" => (ImageSamples.Prefix(ImageSamples.Png(), ImageSamples.Png().Length / 2), "media.truncated"),
        "truncated jpeg" => (ImageSamples.Prefix(ImageSamples.Jpeg(), ImageSamples.Jpeg().Length / 2), "media.truncated"),
        "truncated webp" => (ImageSamples.Prefix(ImageSamples.WebPLossy(), ImageSamples.WebPLossy().Length - 3), "media.truncated"),
        "png with a bad checksum" => (ImageSamples.With(ImageSamples.Png(), 19, 0x7F), "media.corrupt"),
        "png signature then a page" => (ImageSamples.Concat(ImageSamples.PngSignature, ImageSamples.Text("<html><script>alert(1)</script></html>")), "media.corrupt"),
        "jpeg start then a page" => (ImageSamples.Concat([0xFF, 0xD8], ImageSamples.Text("<html><script>alert(1)</script></html>")), "media.corrupt"),
        "webp header then a page" => (ImageSamples.Concat(ImageSamples.WebPLossless()[..12], ImageSamples.Text("<html><script>alert(1)</script></html>")), "media.truncated"),
        "png with no end" => (ImageSamples.Concat(ImageSamples.PngSignature, ImageSamples.PngHeader(2, 2), ImageSamples.PngChunk("IDAT", [1, 2, 3])), "media.truncated"),
        "animated png" => (ImageSamples.PngOf(2, 2, ImageSamples.PngChunk("acTL", new byte[8])), "media.animated"),
        "animated webp" => (ImageSamples.WebPAnimated(), "media.animated"),
        "jpeg with arithmetic coding" => (ImageSamples.With(ImageSamples.Jpeg(), ImageSamples.JpegMarkerAt(ImageSamples.Jpeg(), 0xC0) + 1, 0xC9), "media.unsupported_encoding"),
        "gif that is also a script" => (ImageSamples.Text("GIF89a/*\0\0\0\0*/=1;alert(document.cookie);"), "media.unsupported_type"),
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, null),
    };

    [Theory]
    [MemberData(nameof(HostileFiles))]
    public async Task A_file_that_is_not_a_whole_picture_of_the_three_kinds_is_refused_with_the_reason_whatever_it_is_called_and_said_to_be(string name)
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var (file, code) = Hostile(name);

        // Called a PNG and declared one, as an attacker would: the name and the type are the first thing a naive check believes.
        await RefusedAsync(administrator, file, code, "login-logo", "logo.png", "image/png");
        await RefusedAsync(administrator, file, code, "login-background", "photo.jpeg", "image/jpeg");
    }

    [Fact]
    public async Task What_follows_the_end_of_a_picture_is_kept_as_it_came_and_served_as_it_was_stored_not_cleaned_and_not_run()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var tail = ImageSamples.Text("<html><script>alert(document.cookie)</script></html>");
        var png = ImageSamples.Concat(ImageSamples.Png(), tail);

        try
        {
            var media = await UploadAsync(administrator, png);
            var row = await AssetRowAsync(media.Id());

            File.ReadAllBytes(PathOf(row)).ShouldBe(png, "what is stored is what was uploaded, tail and all: nothing is re-encoded");
            row["size_bytes"].ShouldBe(png.Length.ToString(CultureInfo.InvariantCulture));
            row["checksum"].ShouldBe(Sha256(png));

            using var client = platform.Administration.CreateClient();
            using var served = await client.GetAsync(media.StringProperty("url"), Ct);
            (await served.Content.ReadAsByteArrayAsync(Ct)).ShouldBe(png);
            served.Content.Headers.ContentType!.MediaType.ShouldBe("image/png");
            served.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    [Fact]
    public async Task A_script_in_a_chunk_a_segment_or_a_comment_of_a_real_picture_is_data_and_is_served_under_the_picture_type_with_headers_that_stop_it_running()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var script = ImageSamples.Text("<script>alert(1)</script>");
        var png = ImageSamples.PngOf(4, 4, ImageSamples.PngChunk("tEXt", ImageSamples.Concat(ImageSamples.Text("Comment\0"), script)));

        try
        {
            var media = await UploadAsync(administrator, png, fileName: "ok.html");

            using var client = platform.Administration.CreateClient();
            using var served = await client.GetAsync(media.StringProperty("url"), Ct);

            (await served.Content.ReadAsByteArrayAsync(Ct)).ShouldBe(png);
            served.Content.Headers.ContentType!.MediaType.ShouldBe("image/png");
            served.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);
            served.Headers.GetValues("Content-Security-Policy").ShouldBe(["default-src 'none'"]);
            served.Content.Headers.ContentDisposition!.DispositionType.ShouldBe("inline");
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    // ---- the form ---------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_form_with_no_file_and_one_whose_file_has_another_name_are_refused_against_the_file_field()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);

        using var none = await SettingsKit.SendAsync(platform, administrator, HttpMethod.Post, SettingsKit.MediaUrl, new MultipartFormDataContent { { new StringContent("login-logo"), "purpose" } });
        using var other = await SettingsKit.SendAsync(platform, administrator, HttpMethod.Post, SettingsKit.MediaUrl, SettingsKit.Upload(ImageSamples.Png(), partName: "image"));

        (await none.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed")).FieldErrors("file").ShouldBe(["Choose an image to upload."]);
        (await other.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed")).FieldsOf().ShouldBe(["file"]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("favicon")]
    [InlineData("Login-Logo")]
    [InlineData("login-logo ")]
    [InlineData("../login-logo")]
    public async Task A_purpose_that_is_missing_or_is_not_one_is_refused_against_the_purpose_field_and_the_file_is_not_kept(string? purpose)
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);

        var problem = await RefusedAsync(administrator, ImageSamples.Png(), "validation_failed", purpose!, field: "purpose");

        problem.FieldErrors("purpose").ShouldBe(["Say what the image is for: login-logo or login-background."]);
    }

    [Fact]
    public async Task Two_purposes_in_one_form_are_not_a_purpose()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var form = SettingsKit.Upload(ImageSamples.Png(), "login-logo");
        form.Add(new StringContent("login-background"), "purpose");

        using var response = await SettingsKit.SendAsync(platform, administrator, HttpMethod.Post, SettingsKit.MediaUrl, form);

        (await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed")).FieldsOf().ShouldBe(["purpose"]);
    }

    [Fact]
    public async Task A_body_that_is_not_a_form_is_the_415_of_the_platform_not_a_page_of_the_framework()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);

        using var response = await administrator.PostAsync(SettingsKit.MediaUrl, """{"purpose":"login-logo"}""");

        await response.ProblemAsync(HttpStatusCode.UnsupportedMediaType, "unsupported_media_type");
    }

    [Fact]
    public async Task A_form_that_is_broken_is_a_400_in_the_standard_form()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        using var content = new StringContent("--nope\r\nthis is not a multipart body", System.Text.Encoding.UTF8);
        content.Headers.ContentType = System.Net.Http.Headers.MediaTypeHeaderValue.Parse("multipart/form-data; boundary=expected");

        using var response = await SettingsKit.SendAsync(platform, administrator, HttpMethod.Post, SettingsKit.MediaUrl, content);

        (await response.ProblemAsync(HttpStatusCode.BadRequest)).FieldsOf().ShouldBe(["file"]);
    }

    // ---- replacing ---------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_new_picture_takes_the_place_of_the_old_one_which_loses_its_file_and_its_row_in_the_same_save()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);

        try
        {
            var first = await UploadAsync(administrator, ImageSamples.Png(), "login-logo", "first.png");
            var firstRow = await AssetRowAsync(first.Id());
            File.Exists(PathOf(firstRow)).ShouldBeTrue();

            var second = await UploadAsync(administrator, ImageSamples.Jpeg(), "login-logo", "second.jpg");
            var secondRow = await AssetRowAsync(second.Id());

            (await AssetRowAsync(first.Id()))["is_deleted"].ShouldBe("true", "the row is kept, flagged, like every deleted row");
            File.Exists(PathOf(firstRow)).ShouldBeFalse("the old file is gone from the disk");
            secondRow["is_deleted"].ShouldBe("false");
            File.ReadAllBytes(PathOf(secondRow)).ShouldBe(ImageSamples.Jpeg());

            var page = await OkAsync(await administrator.GetAsync(SettingsKit.LoginPageUrl));
            page.GetProperty("logoAssetId").GetInt64().ShouldBe(second.Id());
            page.GetProperty("logo").StringProperty("fileName").ShouldBe("second.jpg");

            using var client = platform.Administration.CreateClient();
            using var oldOne = await client.GetAsync(first.StringProperty("url"), Ct);
            await oldOne.ProblemAsync(HttpStatusCode.NotFound, "media.not_found");
            using var newOne = await client.GetAsync(second.StringProperty("url"), Ct);
            newOne.StatusCode.ShouldBe(HttpStatusCode.OK);

            var branding = await OkAsync(await client.GetAsync(SettingsKit.BrandingUrl, Ct));
            branding.GetProperty("loginPage").StringProperty("logoUrl").ShouldBe(second.StringProperty("url"));
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    [Fact]
    public async Task The_logo_and_the_background_are_two_pictures_and_one_does_not_replace_the_other()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);

        try
        {
            var logo = await UploadAsync(administrator, ImageSamples.Png(), "login-logo");
            var background = await UploadAsync(administrator, ImageSamples.Jpeg(), "login-background");

            var page = await OkAsync(await administrator.GetAsync(SettingsKit.LoginPageUrl));

            (page.GetProperty("logoAssetId").GetInt64(), page.GetProperty("backgroundAssetId").GetInt64()).ShouldBe((logo.Id(), background.Id()));
            (await AssetRowAsync(logo.Id()))["is_deleted"].ShouldBe("false");
            File.Exists(PathOf(await AssetRowAsync(logo.Id()))).ShouldBeTrue();
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    [Fact]
    public async Task Saving_the_page_with_the_pictures_ids_keeps_them_and_leaving_one_out_takes_it_off_with_its_file_and_its_row()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);

        try
        {
            var logo = await UploadAsync(administrator, ImageSamples.Png(), "login-logo");
            var background = await UploadAsync(administrator, ImageSamples.Jpeg(), "login-background");
            var logoRow = await AssetRowAsync(logo.Id());
            var backgroundRow = await AssetRowAsync(background.Id());

            var kept = await OkAsync(await administrator.PutAsync(
                SettingsKit.LoginPageUrl,
                JsonSerializer.Serialize(new { headline = "Welcome", logoAssetId = logo.Id(), backgroundAssetId = background.Id() })));
            kept.GetProperty("logoAssetId").GetInt64().ShouldBe(logo.Id());
            kept.GetProperty("backgroundAssetId").GetInt64().ShouldBe(background.Id());
            File.Exists(PathOf(logoRow)).ShouldBeTrue();

            var taken = await OkAsync(await administrator.PutAsync(SettingsKit.LoginPageUrl, JsonSerializer.Serialize(new { headline = "Welcome", backgroundAssetId = background.Id() })));

            taken.GetProperty("logoAssetId").ValueKind.ShouldBe(JsonValueKind.Null);
            taken.GetProperty("logo").ValueKind.ShouldBe(JsonValueKind.Null);
            taken.GetProperty("backgroundAssetId").GetInt64().ShouldBe(background.Id());
            (await AssetRowAsync(logo.Id()))["is_deleted"].ShouldBe("true");
            File.Exists(PathOf(logoRow)).ShouldBeFalse();
            File.Exists(PathOf(backgroundRow)).ShouldBeTrue("the other picture is not touched");

            using var client = platform.Administration.CreateClient();
            using var gone = await client.GetAsync(logo.StringProperty("url"), Ct);
            await gone.ProblemAsync(HttpStatusCode.NotFound, "media.not_found");
            (await OkAsync(await client.GetAsync(SettingsKit.BrandingUrl, Ct))).GetProperty("loginPage").GetProperty("logoUrl").ValueKind.ShouldBe(JsonValueKind.Null);
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    [Fact]
    public async Task Two_uploads_of_the_same_picture_at_the_same_moment_both_succeed_and_exactly_one_picture_and_one_file_are_left()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        await SettingsKit.ForgetLoginPageAsync();

        try
        {
            var responses = await Task.WhenAll(
                SettingsKit.UploadAsync(platform, administrator, ImageSamples.Png(), "login-logo", "one.png"),
                SettingsKit.UploadAsync(platform, administrator, ImageSamples.Jpeg(), "login-logo", "two.jpg"));
            var made = new List<long>();
            foreach (var response in responses)
            {
                made.Add((await OkAsync(response, HttpStatusCode.Created)).Id());
            }

            var live = await AdminDb.RowsAsync("SELECT id::text, storage_path FROM administration.media_assets WHERE purpose = 'login-logo' AND NOT is_deleted");
            live.Count.ShouldBe(1, "one picture for the logo");
            made.ShouldContain(long.Parse(live[0][0], CultureInfo.InvariantCulture));

            var page = await OkAsync(await administrator.GetAsync(SettingsKit.LoginPageUrl));
            page.GetProperty("logoAssetId").GetInt64().ToString(CultureInfo.InvariantCulture).ShouldBe(live[0][0]);

            foreach (var id in made)
            {
                var row = await AssetRowAsync(id);
                File.Exists(PathOf(row)).ShouldBe(row["is_deleted"] == "false", "a file exists exactly while its row does");
            }
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    // ---- a disk that cannot be written to ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_media_folder_that_cannot_be_made_is_a_result_not_a_500_and_nothing_is_kept_and_the_page_still_works()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);

        // The folder is replaced by a file: nothing can be made in it, and it cannot be made again.
        if (Directory.Exists(platform.MediaFolder))
        {
            Directory.Delete(platform.MediaFolder, recursive: true);
        }

        await File.WriteAllTextAsync(platform.MediaFolder, "not a folder", Ct);

        try
        {
            using var response = await SettingsKit.UploadAsync(platform, administrator, ImageSamples.Png());

            var problem = await response.ProblemAsync(HttpStatusCode.UnprocessableEntity, "media.storage_unavailable");
            problem.GetProperty("detail").GetString().ShouldBe("The image could not be saved on the server right now. Try again later, or ask an administrator to check where images are stored.");
            (await AdminDb.RowsAsync("SELECT count(*) FROM administration.media_assets WHERE created_by = @user", ("user", administrator.UserId)))[0][0].ShouldBe("0");

            // Everything else about the page works.
            (await administrator.PutAsync(SettingsKit.LoginPageUrl, """{"headline":"Still working"}""")).StatusCode.ShouldBe(HttpStatusCode.OK);
        }
        finally
        {
            File.Delete(platform.MediaFolder);
            Directory.CreateDirectory(platform.MediaFolder);
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    [Fact]
    public async Task A_media_folder_that_cannot_be_written_to_is_a_result_not_a_500_and_what_is_already_there_is_untouched()
    {
        if (OperatingSystem.IsWindows() || Environment.UserName == "root")
        {
            return; // permissions do not stop the file system there
        }

        var administrator = await SettingsKit.AdministratorAsync(platform);
        var kept = await UploadAsync(administrator, ImageSamples.Png(), "login-logo", "kept.png");
        var keptRow = await AssetRowAsync(kept.Id());
        var mode = File.GetUnixFileMode(platform.MediaFolder);
        File.SetUnixFileMode(platform.MediaFolder, UnixFileMode.UserRead | UnixFileMode.UserExecute);

        try
        {
            using var response = await SettingsKit.UploadAsync(platform, administrator, ImageSamples.Jpeg(), "login-logo", "new.jpg");

            await response.ProblemAsync(HttpStatusCode.UnprocessableEntity, "media.storage_unavailable");
            (await AssetRowAsync(kept.Id()))["is_deleted"].ShouldBe("false", "the picture the page had is still the page's: a replacement that could not be kept replaces nothing");
            File.Exists(PathOf(keptRow)).ShouldBeTrue();
            (await OkAsync(await administrator.GetAsync(SettingsKit.LoginPageUrl))).GetProperty("logoAssetId").GetInt64().ShouldBe(kept.Id());
        }
        finally
        {
            File.SetUnixFileMode(platform.MediaFolder, mode);
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    [Fact]
    public async Task A_picture_whose_file_has_gone_is_not_found_and_not_a_server_error_and_it_can_still_be_replaced_and_taken_off()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);

        try
        {
            var lost = await UploadAsync(administrator, ImageSamples.Png(), "login-logo");
            File.Delete(PathOf(await AssetRowAsync(lost.Id())));

            using var client = platform.Administration.CreateClient();
            using var missing = await client.GetAsync(lost.StringProperty("url"), Ct);
            await missing.ProblemAsync(HttpStatusCode.NotFound, "media.not_found");

            // The page still reads, and a new picture takes the place of the one whose file is gone (deleting a file that is not there is not a failure).
            (await administrator.GetAsync(SettingsKit.LoginPageUrl)).StatusCode.ShouldBe(HttpStatusCode.OK);
            var replacement = await UploadAsync(administrator, ImageSamples.Jpeg(), "login-logo");
            (await AssetRowAsync(lost.Id()))["is_deleted"].ShouldBe("true");

            File.Delete(PathOf(await AssetRowAsync(replacement.Id())));
            (await administrator.PutAsync(SettingsKit.LoginPageUrl, "{}")).StatusCode.ShouldBe(HttpStatusCode.OK);
            (await AssetRowAsync(replacement.Id()))["is_deleted"].ShouldBe("true");
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    // ---- the front door ----------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Through_the_gateway_a_form_with_a_file_in_it_arrives_whole_and_is_kept_and_served()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var png = ImageSamples.PngOfExactSize(32, 32, 500_000);

        try
        {
            var media = await UploadAsync(administrator, png, "login-background", "wide.png", throughTheGateway: true);

            File.ReadAllBytes(PathOf(await AssetRowAsync(media.Id()))).ShouldBe(png, "the bytes that went through the gateway are the bytes that were stored");

            using var client = platform.Gateway.CreateClient();
            using var served = await client.GetAsync(media.StringProperty("url"), Ct);
            served.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await served.Content.ReadAsByteArrayAsync(Ct)).ShouldBe(png);
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    [Fact]
    public async Task Through_the_gateway_a_refusal_is_the_same_refusal()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);

        using var response = await SettingsKit.UploadAsync(platform, administrator, ImageSamples.Gif(), "login-logo", "logo.png", "image/png", throughTheGateway: true);

        var problem = await response.ProblemAsync(HttpStatusCode.BadRequest, "media.unsupported_type");
        problem.FieldsOf().ShouldBe(["file"]);
    }

    [Fact]
    public async Task Through_the_gateway_a_body_over_the_limit_is_refused_and_nothing_is_kept()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var enormous = ImageSamples.Concat(ImageSamples.Png(), new byte[7 * 1024 * 1024]);
        var filesBefore = SettingsKit.FilesIn(platform);

        using var response = await SettingsKit.UploadAsync(platform, administrator, enormous, "login-background", throughTheGateway: true);

        ((int)response.StatusCode).ShouldBeInRange(400, 499, "stopped by the gateway (413) or, failing that, by the service (400)");
        SettingsKit.FilesIn(platform).ShouldBe(filesBefore);
    }

    [Fact]
    public async Task The_gateway_gives_the_upload_route_alone_the_room_for_the_largest_picture_and_the_form_around_it()
    {
        var provider = (Yarp.ReverseProxy.Configuration.IProxyConfigProvider)platform.Gateway.Services.GetService(typeof(Yarp.ReverseProxy.Configuration.IProxyConfigProvider))!;
        var routes = provider.GetConfig().Routes.ToDictionary(route => route.RouteId, route => route);

        routes["administration-media-upload"].Match.Path.ShouldBe("/api/v1/settings/media");
        routes["administration-media-upload"].MaxRequestBodySize.ShouldBe(6L * 1024 * 1024);
        routes["administration-media-upload"].ClusterId.ShouldBe("administration");
        routes["administration-settings"].MaxRequestBodySize.ShouldBeNull("every other settings route keeps the server's own limit");
        // The other routes with a limit of their own take the files of customers, of suppliers and of RFQs.
        routes["administration-customer-file-upload"].Match.Path.ShouldBe("/api/v1/operations/customer-files");
        routes["administration-customer-file-upload"].MaxRequestBodySize.ShouldBe(Administration.API.Controllers.CustomerFilesController.MaxRequestBytes);
        routes["administration-supplier-file-upload"].Match.Path.ShouldBe("/api/v1/operations/supplier-files");
        routes["administration-supplier-file-upload"].MaxRequestBodySize.ShouldBe(Administration.API.Controllers.SupplierFilesController.MaxRequestBytes);
        routes["administration-rfq-file-upload"].Match.Path.ShouldBe("/api/v1/operations/rfq-files");
        routes["administration-rfq-file-upload"].MaxRequestBodySize.ShouldBe(Administration.API.Controllers.RfqFilesController.MaxRequestBytes);
        routes["administration-rfq-bid-file-upload"].Match.Path.ShouldBe("/api/v1/operations/rfq-bid-files");
        routes["administration-rfq-bid-file-upload"].MaxRequestBodySize.ShouldBe(Administration.API.Controllers.RfqBidFilesController.MaxRequestBytes);
        routes["administration-supplier-quotation-file-upload"].Match.Path.ShouldBe("/api/v1/operations/supplier-quotation-files");
        routes["administration-supplier-quotation-file-upload"].MaxRequestBodySize.ShouldBe(Administration.API.Controllers.SupplierQuotationFilesController.MaxRequestBytes);
        routes["administration-supplier-quotation-file-upload"].ClusterId.ShouldBe("administration");
        routes["administration-proposal-file-upload"].Match.Path.ShouldBe("/api/v1/operations/proposal-files");
        routes["administration-proposal-file-upload"].MaxRequestBodySize.ShouldBe(Administration.API.Controllers.ProposalFilesController.MaxRequestBytes);
        routes["administration-proposal-file-upload"].ClusterId.ShouldBe("administration");
        // And the one that takes a customer's list of product groups, an Excel file that is read and not kept.
        routes["administration-product-group-import"].Match.Path.ShouldBe("/api/v1/procurement/product-groups/import");
        routes["administration-product-group-import"].MaxRequestBodySize.ShouldBe(Administration.API.Controllers.ProductGroupsController.MaxRequestBytes);
        routes["administration-product-group-import"].ClusterId.ShouldBe("administration");
        // And the one that takes a vendor list, which is read and not kept either.
        routes["administration-supplier-import"].Match.Path.ShouldBe("/api/v1/operations/suppliers/import");
        routes["administration-supplier-import"].MaxRequestBodySize.ShouldBe(Administration.API.Controllers.SupplierImportController.MaxRequestBytes);
        routes["administration-supplier-import"].ClusterId.ShouldBe("administration");
        routes.Where(route => route.Key is not ("administration-media-upload" or "administration-customer-file-upload" or "administration-supplier-file-upload" or "administration-rfq-file-upload" or "administration-rfq-bid-file-upload" or "administration-supplier-quotation-file-upload" or "administration-proposal-file-upload" or "administration-product-group-import" or "administration-supplier-import"))
            .ShouldAllBe(route => route.Value.MaxRequestBodySize == null);
        await Task.CompletedTask;
    }

    [Fact]
    public void The_service_holds_the_same_line_on_the_action_that_takes_the_upload()
    {
        var upload = typeof(Administration.API.Controllers.MediaController).GetMethod(nameof(Administration.API.Controllers.MediaController.Post))!;

        upload.GetCustomAttributesData().Single(data => data.AttributeType == typeof(Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute)).ConstructorArguments[0].Value.ShouldBe(6L * 1024 * 1024);
        Administration.API.Controllers.MediaController.MaxRequestBytes.ShouldBe(6L * 1024 * 1024);

        var import = typeof(Administration.API.Controllers.ProductGroupsController).GetMethod(nameof(Administration.API.Controllers.ProductGroupsController.Import))!;
        import.GetCustomAttributesData().Single(data => data.AttributeType == typeof(Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute)).ConstructorArguments[0].Value.ShouldBe(Administration.API.Controllers.ProductGroupsController.MaxRequestBytes);
    }
}
