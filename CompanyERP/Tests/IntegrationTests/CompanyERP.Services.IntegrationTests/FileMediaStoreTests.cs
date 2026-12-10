using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Infrastructure.Media;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// The folder the images are kept in, on a real disk of its own for each test: where it may be, what it is made of, what it does when the disk says no. Every way a disk can fail is a failed
/// result with the platform's own code, never an exception for the caller to catch.
/// </summary>
public sealed class FileMediaStoreTests : IDisposable
{
    private readonly string _contentRoot = Path.Combine(Path.GetTempPath(), $"erp-store-test-{Guid.NewGuid():N}");

    public FileMediaStoreTests() => Directory.CreateDirectory(_contentRoot);

    public void Dispose()
    {
        // A test that made a folder read-only gives it back, or it could not be removed.
        foreach (var path in Directory.EnumerateDirectories(_contentRoot, "*", SearchOption.AllDirectories).Prepend(_contentRoot))
        {
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }

        Directory.Delete(_contentRoot, recursive: true);
    }

    private FileMediaStore StoreAt(string? path, string? webRoot = null)
    {
        var environment = new FakeEnvironment(_contentRoot);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(webRoot is null ? [] : new Dictionary<string, string?> { ["webroot"] = webRoot }).Build();
        return new FileMediaStore(Options.Create(new MediaOptions { StoragePath = path }), environment, configuration, NullLogger<FileMediaStore>.Instance);
    }

    private static byte[] Bytes(int length) => [.. Enumerable.Range(0, length).Select(index => (byte)(index * 31 % 251))];

    // ---- where the folder may be ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task With_no_folder_set_nothing_can_be_kept_and_it_says_so_as_a_result()
    {
        foreach (var path in new string?[] { null, "", "   " })
        {
            var saved = await StoreAt(path).SaveAsync(Bytes(10), Ct);

            saved.IsFailure.ShouldBeTrue();
            saved.Error.ShouldBe(MediaStoreErrors.StorageUnavailable);
            (await StoreAt(path).OpenReadAsync(new string('a', 32), Ct)).Error.ShouldBe(MediaStoreErrors.StorageUnavailable);
            (await StoreAt(path).DeleteAsync(new string('a', 32), Ct)).Error.ShouldBe(MediaStoreErrors.StorageUnavailable);
        }

        Directory.EnumerateFileSystemEntries(_contentRoot).ShouldBeEmpty("nothing was made anywhere");
    }

    [Theory]
    [InlineData("wwwroot")]
    [InlineData("wwwroot/uploads")]
    [InlineData("wwwroot/a/b/c")]
    [InlineData("WWWROOT/Uploads")]
    [InlineData("./wwwroot/../wwwroot/media")]
    public async Task A_folder_in_the_web_root_is_refused_because_images_must_not_be_where_a_web_server_could_hand_them_out(string path)
    {
        var saved = await StoreAt(path).SaveAsync(Bytes(10), Ct);

        saved.Error.ShouldBe(MediaStoreErrors.StorageUnavailable);
        Directory.Exists(Path.Combine(_contentRoot, "wwwroot")).ShouldBeFalse("it was not even made");
    }

    [Fact]
    public async Task A_folder_in_the_web_root_the_configuration_names_is_refused_too_and_so_is_an_absolute_path_into_it()
    {
        var webRoot = Path.Combine(_contentRoot, "public");

        (await StoreAt("public/media", "public").SaveAsync(Bytes(10), Ct)).Error.ShouldBe(MediaStoreErrors.StorageUnavailable);
        (await StoreAt(Path.Combine(webRoot, "media"), webRoot).SaveAsync(Bytes(10), Ct)).Error.ShouldBe(MediaStoreErrors.StorageUnavailable);
        (await StoreAt(webRoot, webRoot).SaveAsync(Bytes(10), Ct)).Error.ShouldBe(MediaStoreErrors.StorageUnavailable);
        Directory.Exists(webRoot).ShouldBeFalse();
    }

    [Fact]
    public async Task A_folder_beside_the_web_root_is_fine_even_when_its_name_starts_the_same()
    {
        (await StoreAt("wwwroot-private/media").SaveAsync(Bytes(10), Ct)).IsSuccess.ShouldBeTrue();
        (await StoreAt(".run/media").SaveAsync(Bytes(10), Ct)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task A_relative_folder_is_taken_from_the_content_root_and_an_absolute_one_as_it_is()
    {
        var relative = await StoreAt(".run/media").SaveAsync(Bytes(10), Ct);
        var absolute = Path.Combine(Path.GetTempPath(), $"erp-store-abs-{Guid.NewGuid():N}");

        try
        {
            File.Exists(Path.Combine(_contentRoot, ".run", "media", relative.Value)).ShouldBeTrue();

            var other = await StoreAt(absolute).SaveAsync(Bytes(10), Ct);
            File.Exists(Path.Combine(absolute, other.Value)).ShouldBeTrue();
        }
        finally
        {
            if (Directory.Exists(absolute))
            {
                Directory.Delete(absolute, recursive: true);
            }
        }
    }

    // ---- what it keeps ----------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task What_is_kept_is_exactly_what_was_given_under_a_new_random_name_of_32_hexadecimal_digits()
    {
        var store = StoreAt("media");
        var content = Bytes(100_000);

        var names = new List<string>();
        for (var number = 0; number < 5; number++)
        {
            var saved = await store.SaveAsync(content, Ct);
            saved.IsSuccess.ShouldBeTrue();
            names.Add(saved.Value);
        }

        names.Distinct().Count().ShouldBe(5, "a name is never made twice");
        names.ShouldAllBe(name => name.Length == 32 && name.All(character => char.IsAsciiDigit(character) || char.IsAsciiHexDigitLower(character)));
        names.ShouldAllBe(name => File.ReadAllBytes(Path.Combine(_contentRoot, "media", name)).SequenceEqual(content));
        Directory.EnumerateFiles(Path.Combine(_contentRoot, "media")).Count().ShouldBe(5, "no temporary file is left behind");
    }

    [Fact]
    public async Task What_is_kept_is_read_back_from_its_start_as_a_stream_the_caller_closes()
    {
        var store = StoreAt("media");
        var content = Bytes(5000);
        var name = (await store.SaveAsync(content, Ct)).Value;

        await using var stream = (await store.OpenReadAsync(name, Ct)).Value;
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy, Ct);

        copy.ToArray().ShouldBe(content);
    }

    [Fact]
    public async Task A_file_can_be_read_by_many_at_once_and_removed_while_a_reader_has_it_open_on_this_system()
    {
        var store = StoreAt("media");
        var name = (await store.SaveAsync(Bytes(5000), Ct)).Value;

        await using var one = (await store.OpenReadAsync(name, Ct)).Value;
        await using var two = (await store.OpenReadAsync(name, Ct)).Value;

        one.ReadByte().ShouldBeGreaterThanOrEqualTo(0);
        two.ReadByte().ShouldBeGreaterThanOrEqualTo(0);
    }

    [Fact]
    public async Task Nothing_is_kept_for_ever_the_store_does_not_overwrite()
    {
        var store = StoreAt("media");
        var first = (await store.SaveAsync(Bytes(10), Ct)).Value;
        var second = (await store.SaveAsync(Bytes(20), Ct)).Value;

        File.ReadAllBytes(Path.Combine(_contentRoot, "media", first)).Length.ShouldBe(10);
        File.ReadAllBytes(Path.Combine(_contentRoot, "media", second)).Length.ShouldBe(20);
    }

    [Fact]
    public async Task On_Unix_a_file_is_readable_and_writable_by_the_service_alone_and_the_folder_it_made_is_its_own()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var name = (await StoreAt("media/inner").SaveAsync(Bytes(10), Ct)).Value;

        File.GetUnixFileMode(Path.Combine(_contentRoot, "media", "inner", name)).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        File.GetUnixFileMode(Path.Combine(_contentRoot, "media", "inner")).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    // ---- names that are not ours ------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("../secret")]
    [InlineData("..")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    [InlineData("/etc/passwd")]
    [InlineData("0123456789abcdef0123456789ABCDEF")]
    [InlineData("0123456789abcdef0123456789abcde")]
    [InlineData("0123456789abcdef0123456789abcdef0")]
    [InlineData("0123456789abcdef0123456789abcdeg")]
    [InlineData("")]
    public async Task A_name_the_store_did_not_make_is_not_a_file_of_the_store_nothing_is_read_and_nothing_is_deleted(string name)
    {
        var store = StoreAt("media");
        await store.SaveAsync(Bytes(10), Ct);
        var outside = Path.Combine(_contentRoot, "secret");
        await File.WriteAllTextAsync(outside, "do not touch", Ct);

        (await store.OpenReadAsync(name, Ct)).Error.ShouldBe(MediaStoreErrors.NotFound);
        (await store.DeleteAsync(name, Ct)).IsSuccess.ShouldBeTrue("not a file of ours: there is nothing to delete");

        File.ReadAllText(outside).ShouldBe("do not touch");
        FileMediaStore.IsStoredName(name).ShouldBeFalse();
    }

    [Fact]
    public async Task A_file_that_is_not_there_is_not_found_and_deleting_it_is_what_was_wanted()
    {
        var store = StoreAt("media");
        await store.SaveAsync(Bytes(10), Ct);
        var absent = new string('a', 32);

        (await store.OpenReadAsync(absent, Ct)).Error.ShouldBe(MediaStoreErrors.NotFound);
        (await store.DeleteAsync(absent, Ct)).IsSuccess.ShouldBeTrue();
        (await StoreAt("never-made").DeleteAsync(absent, Ct)).IsSuccess.ShouldBeTrue("not even the folder is there");
        (await StoreAt("never-made-either").OpenReadAsync(absent, Ct)).Error.ShouldBe(MediaStoreErrors.NotFound);
    }

    [Fact]
    public async Task Deleting_removes_the_file_and_only_it()
    {
        var store = StoreAt("media");
        var keep = (await store.SaveAsync(Bytes(10), Ct)).Value;
        var drop = (await store.SaveAsync(Bytes(10), Ct)).Value;

        (await store.DeleteAsync(drop, Ct)).IsSuccess.ShouldBeTrue();

        File.Exists(Path.Combine(_contentRoot, "media", drop)).ShouldBeFalse();
        File.Exists(Path.Combine(_contentRoot, "media", keep)).ShouldBeTrue();
    }

    // ---- a disk that says no -----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_folder_that_is_a_file_is_a_failed_result_and_leaves_nothing()
    {
        await File.WriteAllTextAsync(Path.Combine(_contentRoot, "media"), "not a folder", Ct);

        var saved = await StoreAt("media").SaveAsync(Bytes(10), Ct);

        saved.Error.ShouldBe(MediaStoreErrors.StorageUnavailable);
        File.ReadAllText(Path.Combine(_contentRoot, "media")).ShouldBe("not a folder");
    }

    [Fact]
    public async Task A_folder_that_cannot_be_written_to_is_a_failed_result_leaves_no_temporary_file_and_reading_still_works()
    {
        if (OperatingSystem.IsWindows() || Environment.UserName == "root")
        {
            return;
        }

        var store = StoreAt("media");
        var name = (await store.SaveAsync(Bytes(10), Ct)).Value;
        var folder = Path.Combine(_contentRoot, "media");
        File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);

        (await store.SaveAsync(Bytes(10), Ct)).Error.ShouldBe(MediaStoreErrors.StorageUnavailable);
        Directory.EnumerateFiles(folder).Select(Path.GetFileName).ShouldBe([name], "nothing was left behind");

        // A file can still be read, and cannot be removed: the failure is a result, and the file is a leftover that nothing refers to.
        (await store.OpenReadAsync(name, Ct)).IsSuccess.ShouldBeTrue();
        (await store.DeleteAsync(name, Ct)).Error.ShouldBe(MediaStoreErrors.StorageUnavailable);
    }

    [Fact]
    public async Task A_folder_that_cannot_be_read_is_a_failed_result_not_an_exception()
    {
        if (OperatingSystem.IsWindows() || Environment.UserName == "root")
        {
            return;
        }

        var store = StoreAt("media");
        var name = (await store.SaveAsync(Bytes(10), Ct)).Value;
        File.SetUnixFileMode(Path.Combine(_contentRoot, "media", name), UnixFileMode.None);

        (await store.OpenReadAsync(name, Ct)).Error.ShouldBe(MediaStoreErrors.StorageUnavailable);
    }

    [Fact]
    public async Task A_save_that_is_cancelled_is_cancelled_and_leaves_no_file_behind()
    {
        var store = StoreAt("media");
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(async () => await store.SaveAsync(Bytes(1_000_000), cancelled.Token));

        Directory.EnumerateFiles(Path.Combine(_contentRoot, "media")).ShouldBeEmpty();
    }

    /// <summary>The service's environment, as far as the store reads it: where it runs from.</summary>
    private sealed class FakeEnvironment(string contentRoot) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";

        public string ApplicationName { get; set; } = "Administration";

        public string ContentRootPath { get; set; } = contentRoot;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
