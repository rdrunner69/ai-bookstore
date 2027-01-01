using AIBookstore.Application.Pictures;
using AIBookstore.Infrastructure.Pictures;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;

namespace AIBookstore.Infrastructure.Tests;

// Issue #56, audit L3: an unreadable stored picture is logged by reason code alone.
public sealed class PictureStoreLoggingTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("pictures-");
    private readonly RecordingLogger _logger = new();
    private readonly EncryptedPictureStore _store;

    public PictureStoreLoggingTests() =>
        _store = new EncryptedPictureStore(
            new LocalFileStorageService(_root.FullName), new EphemeralDataProtectionProvider(), _logger);

    public void Dispose() => _root.Delete(recursive: true);

    private string PathOf(StoredPicture stored) => Path.Combine(_root.FullName, "orders", stored.StorageKey[7..]);

    private async Task<StoredPicture> Saved() => await _store.SaveAsync(SyntheticPictures.Jpeg(), CancellationToken.None);

    private async Task LogsOnly(string message, string storageKey, byte[] wrappedKey)
    {
        var read = await _store.ReadAsync(storageKey, wrappedKey, CancellationToken.None);

        Assert.Equal(PictureReadStatus.Unreadable, read.Status);
        Assert.Equal((LogLevel.Warning, message), Assert.Single(_logger.Entries));
    }

    [Fact]
    public async Task A_cut_off_file_is_logged_as_a_bad_format()
    {
        var stored = await Saved();
        File.WriteAllBytes(PathOf(stored), [1, 2, 3]);

        await LogsOnly("PictureUnreadable Format", stored.StorageKey, stored.WrappedKey);
    }

    [Fact]
    public async Task A_key_that_does_not_unwrap_is_logged_as_such()
    {
        var stored = await Saved();

        await LogsOnly("PictureUnreadable WrappedKey", stored.StorageKey, [1, 2, 3]);
    }

    [Fact]
    public async Task An_altered_file_is_logged_as_bad_content()
    {
        var stored = await Saved();
        var file = File.ReadAllBytes(PathOf(stored));
        file[^1] ^= 1;
        File.WriteAllBytes(PathOf(stored), file);

        await LogsOnly("PictureUnreadable Content", stored.StorageKey, stored.WrappedKey);
    }

    [Fact]
    public async Task A_good_or_missing_picture_logs_nothing()
    {
        var stored = await Saved();

        await _store.ReadAsync(stored.StorageKey, stored.WrappedKey, CancellationToken.None);
        await _store.DeleteAsync(stored.StorageKey, CancellationToken.None);
        await _store.ReadAsync(stored.StorageKey, stored.WrappedKey, CancellationToken.None);

        Assert.Empty(_logger.Entries);
    }

    private sealed class RecordingLogger : ILogger<EncryptedPictureStore>
    {
        public List<(LogLevel, string)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Assert.Null(exception); // an exception's text could hold the key or the path
            Entries.Add((logLevel, formatter(state, exception)));
        }
    }
}
