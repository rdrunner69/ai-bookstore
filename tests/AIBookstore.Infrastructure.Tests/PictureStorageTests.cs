using System.Text;
using AIBookstore.Application.Pictures;
using AIBookstore.Infrastructure.Pictures;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIBookstore.Infrastructure.Tests;

// Issue #56, slice T4
public sealed class LocalFileStorageTests : StorageServiceContract, IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("pictures-");
    private readonly LocalFileStorageService _storage;

    public LocalFileStorageTests() => _storage = new LocalFileStorageService(_root.FullName);

    protected override IStorageService Storage => _storage;

    public void Dispose() => _root.Delete(recursive: true);

    private string[] Files() => Directory.GetFiles(_root.FullName, "*", SearchOption.AllDirectories);

    [Fact]
    public async Task The_file_is_named_by_the_key_alone()
    {
        var key = NewKey();

        await _storage.SaveAsync(key, new byte[] { 1 }, None);

        Assert.Equal(Path.Combine(_root.FullName, "orders", key[7..]), Assert.Single(Files()));
    }

    // Test 17
    [Fact]
    public async Task A_cancelled_save_leaves_no_file()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _storage.SaveAsync(NewKey(), new byte[1024], cts.Token));

        Assert.Empty(Files());
    }

    [Fact]
    public async Task A_save_that_fails_at_the_last_step_leaves_no_file_and_names_no_path()
    {
        var key = NewKey();
        // A folder in the way lets the temporary file be written and the rename fail.
        Directory.CreateDirectory(Path.Combine(_root.FullName, "orders", key[7..]));

        var error = await Assert.ThrowsAsync<StorageException>(() => _storage.SaveAsync(key, new byte[1024], None));

        Assert.Empty(Files());
        Assert.Null(error.InnerException);
        Assert.DoesNotContain(key[7..], error.ToString());
    }

    [Fact]
    public async Task An_abandoned_temporary_file_is_removed_by_the_orphan_listing()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_root.FullName, "orders")).FullName;
        var old = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
        var fresh = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
        var foreign = Path.Combine(folder, "notes.txt");
        foreach (var path in new[] { old, fresh, foreign }) File.WriteAllBytes(path, [1]);
        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-2));
        File.SetLastWriteTimeUtc(foreign, DateTime.UtcNow.AddDays(-2));

        var keys = await _storage.ListOlderThanAsync(DateTimeOffset.UtcNow.AddDays(-1), None);

        Assert.Empty(keys);
        Assert.False(File.Exists(old));
        Assert.True(File.Exists(fresh));
        Assert.True(File.Exists(foreign));
    }
}

public sealed class EncryptedPictureStoreTests : IDisposable
{
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("pictures-");
    private readonly IDataProtectionProvider _protection = new EphemeralDataProtectionProvider();
    private readonly EncryptedPictureStore _store;

    public EncryptedPictureStoreTests() =>
        _store = new EncryptedPictureStore(new LocalFileStorageService(_root.FullName), _protection, NullLogger<EncryptedPictureStore>.Instance);

    public void Dispose() => _root.Delete(recursive: true);

    private string PathOf(StoredPicture stored) => Path.Combine(_root.FullName, "orders", stored.StorageKey[7..]);

    // Test 14
    [Fact]
    public async Task Keys_are_random_and_say_nothing()
    {
        var picture = SyntheticPictures.Jpeg();

        var first = await _store.SaveAsync(picture, None);
        var second = await _store.SaveAsync(picture, None);

        Assert.Matches("^orders/[0-9a-f]{32}$", first.StorageKey);
        Assert.NotEqual(first.StorageKey, second.StorageKey);
        Assert.NotEqual(first.WrappedKey, second.WrappedKey);
        Assert.Equal("StoredPicture", first.ToString());
    }

    // Test 15
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_file_holds_no_picture_signature_and_round_trips(bool png)
    {
        var picture = png ? SyntheticPictures.Png() : SyntheticPictures.Jpeg();

        var stored = await _store.SaveAsync(picture, None);

        var onDisk = Encoding.Latin1.GetString(File.ReadAllBytes(PathOf(stored)));
        foreach (var signature in new[] { "\u00FF\u00D8\u00FF", "\u0089PNG", "JFIF", "IHDR", "IDAT" })
            Assert.DoesNotContain(signature, onDisk, StringComparison.Ordinal);
        var read = await _store.ReadAsync(stored.StorageKey, stored.WrappedKey, None);
        Assert.Equal(PictureReadStatus.Ok, read.Status);
        Assert.Equal(picture, read.Bytes);
    }

    [Fact]
    public async Task The_same_picture_is_encrypted_differently_each_time()
    {
        var picture = SyntheticPictures.Jpeg();

        var first = File.ReadAllBytes(PathOf(await _store.SaveAsync(picture, None)));
        var second = File.ReadAllBytes(PathOf(await _store.SaveAsync(picture, None)));

        Assert.NotEqual(first, second);
    }

    private async Task AssertUnreadable(string storageKey, byte[] wrappedKey)
    {
        var read = await _store.ReadAsync(storageKey, wrappedKey, None);
        Assert.Equal(PictureReadStatus.Unreadable, read.Status);
        Assert.Null(read.Bytes);
    }

    [Theory]
    [InlineData(0)]   // format version
    [InlineData(1)]   // nonce
    [InlineData(13)]  // tag
    [InlineData(-1)]  // ciphertext
    public async Task An_altered_file_fails(int at)
    {
        var stored = await _store.SaveAsync(SyntheticPictures.Jpeg(), None);
        var file = File.ReadAllBytes(PathOf(stored));
        file[at < 0 ? file.Length + at : at] ^= 1;
        File.WriteAllBytes(PathOf(stored), file);

        await AssertUnreadable(stored.StorageKey, stored.WrappedKey);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    [InlineData(29)]
    public async Task A_cut_off_file_fails(int length)
    {
        var stored = await _store.SaveAsync(SyntheticPictures.Jpeg(), None);
        File.WriteAllBytes(PathOf(stored), File.ReadAllBytes(PathOf(stored))[..length]);

        await AssertUnreadable(stored.StorageKey, stored.WrappedKey);
    }

    [Fact]
    public async Task Swapped_files_fail_even_with_their_own_keys()
    {
        var first = await _store.SaveAsync(SyntheticPictures.Jpeg(), None);
        var second = await _store.SaveAsync(SyntheticPictures.Png(), None);
        var firstFile = File.ReadAllBytes(PathOf(first));
        File.Copy(PathOf(second), PathOf(first), overwrite: true);
        File.WriteAllBytes(PathOf(second), firstFile);

        // The row's key fits neither, and the moved file's own key does not fit its new name.
        await AssertUnreadable(first.StorageKey, first.WrappedKey);
        await AssertUnreadable(first.StorageKey, second.WrappedKey);
        await AssertUnreadable(second.StorageKey, first.WrappedKey);
    }

    [Fact]
    public async Task Another_key_ring_or_a_damaged_wrapped_key_fails()
    {
        var stored = await _store.SaveAsync(SyntheticPictures.Jpeg(), None);
        var stranger = new EncryptedPictureStore(new LocalFileStorageService(_root.FullName), new EphemeralDataProtectionProvider(), NullLogger<EncryptedPictureStore>.Instance);

        var read = await stranger.ReadAsync(stored.StorageKey, stored.WrappedKey, None);

        Assert.Equal(PictureReadStatus.Unreadable, read.Status);
        await AssertUnreadable(stored.StorageKey, [1, 2, 3]);
    }

    [Fact]
    public async Task The_data_key_is_wrapped_for_the_order_picture_purpose_only()
    {
        var stored = await _store.SaveAsync(SyntheticPictures.Jpeg(), None);

        var key = _protection.CreateProtector("AIBookstore.File", "order-picture").Unprotect(stored.WrappedKey);

        Assert.Equal(32, key.Length);
        Assert.ThrowsAny<Exception>(() => _protection.CreateProtector("AIBookstore.Field", "order-picture").Unprotect(stored.WrappedKey));
    }

    [Fact]
    public async Task A_missing_file_is_reported_and_delete_removes_it()
    {
        var stored = await _store.SaveAsync(SyntheticPictures.Jpeg(), None);

        await _store.DeleteAsync(stored.StorageKey, None);
        await _store.DeleteAsync(stored.StorageKey, None);

        Assert.False(File.Exists(PathOf(stored)));
        Assert.Equal(PictureReadStatus.Missing, (await _store.ReadAsync(stored.StorageKey, stored.WrappedKey, None)).Status);
    }
}

// Test 16
public sealed class StorageRootTests : IDisposable
{
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory("storage-root-");
    private readonly string _repository;
    private readonly string _contentRoot;
    private readonly string _webRoot;

    public StorageRootTests()
    {
        _repository = Path.Combine(_temp.FullName, "repo");
        _contentRoot = Path.Combine(_repository, "src", "Web");
        _webRoot = Path.Combine(_temp.FullName, "published-wwwroot");
        Directory.CreateDirectory(Path.Combine(_repository, ".git"));
        Directory.CreateDirectory(_contentRoot);
        Directory.CreateDirectory(_webRoot);
    }

    public void Dispose() => _temp.Delete(recursive: true);

    private string Resolve(string? configured) => StorageRoot.Resolve(configured, _contentRoot, _webRoot);

    [Theory]
    [InlineData("repo")]
    [InlineData("repo/files")]
    [InlineData("repo/src/Web")]
    [InlineData("repo/src/Web/wwwroot/files")]
    [InlineData("repo/src/../files")]
    [InlineData("REPO/files")]
    [InlineData("published-wwwroot")]
    [InlineData("published-wwwroot/uploads")]
    public void A_root_in_the_site_or_repository_is_refused(string relative)
    {
        var configured = Path.Combine(_temp.FullName, relative);

        Assert.Throws<InvalidOperationException>(() => Resolve(configured));
    }

    [Fact]
    public void A_root_beside_them_is_accepted()
    {
        var configured = Path.Combine(_temp.FullName, "repo-files");

        Assert.Equal(configured, Resolve(configured));
    }

    [Fact]
    public void A_link_into_the_web_root_is_refused()
    {
        var link = Path.Combine(_temp.FullName, "link");
        try
        {
            Directory.CreateSymbolicLink(link, _webRoot);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Windows without developer mode: a junction needs no privilege.
            using var junction = System.Diagnostics.Process.Start("cmd.exe", $"/c mklink /J \"{link}\" \"{_webRoot}\"");
            junction.WaitForExit();
        }

        Assert.True(Directory.Exists(link), "The link was not created.");
        try
        {
            Assert.Throws<InvalidOperationException>(() => Resolve(Path.Combine(link, "files")));
        }
        finally
        {
            Directory.Delete(link);
        }
    }

    // Audit L1: a second spelling of a folder must not get past the checks above.
    [Theory]
    [InlineData(@"\\?\")]
    [InlineData(@"\\.\")]
    [InlineData(@"\??\")]
    [InlineData("//?/")]
    public void A_device_path_root_is_refused(string prefix) =>
        Assert.Throws<InvalidOperationException>(() => Resolve(prefix + Path.Combine(_webRoot, "files")));

    [Theory]
    [InlineData(@"\\localhost\C$\files")]
    [InlineData(@"\\server\share\files")]
    [InlineData("//localhost/C$/files")]
    public void A_network_path_root_is_refused(string root) =>
        Assert.Throws<InvalidOperationException>(() => Resolve(root));

    [Fact]
    public void A_relative_root_is_refused() =>
        Assert.Throws<InvalidOperationException>(() => Resolve("files"));

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public void The_default_is_under_local_application_data(string? configured) =>
        Assert.Equal(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "AIBookstore", "files"),
            Resolve(configured));

    private IServiceCollection Register(params (string Key, string Value)[] settings)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(settings.ToDictionary(s => s.Key, s => (string?)s.Value))
            .Build();
        return new ServiceCollection().AddStorage(config, _contentRoot, _webRoot);
    }

    [Fact]
    public void Registration_fails_at_startup_for_a_bad_root() =>
        Assert.Throws<InvalidOperationException>(() => Register(("Storage:LocalRoot", _webRoot)));

    [Fact]
    public void Registration_refuses_a_provider_that_does_not_exist_yet() =>
        Assert.Throws<InvalidOperationException>(() => Register(("Storage:Provider", "Blob")));

    [Fact]
    public async Task Registration_gives_an_encrypting_store_that_works()
    {
        var services = Register(("Storage:LocalRoot", Path.Combine(_temp.FullName, "files")));
        services.AddLogging(); // the web host always has it
        services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
        using var provider = services.BuildServiceProvider(validateScopes: true);
        var store = provider.GetRequiredService<IPictureStore>();

        var stored = await store.SaveAsync(new byte[] { 1, 2, 3 }, CancellationToken.None);

        Assert.Equal(new byte[] { 1, 2, 3 }, (await store.ReadAsync(stored.StorageKey, stored.WrappedKey, CancellationToken.None)).Bytes);
        Assert.Single(Directory.GetFiles(Path.Combine(_temp.FullName, "files", "orders")));
    }
}
