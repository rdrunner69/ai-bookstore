using AIBookstore.Application.Pictures;
using AIBookstore.Infrastructure.Pictures;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIBookstore.Infrastructure.Tests;

// Issue #56, audit L2: a failing read must not carry a path or a storage key.
public class PictureStoreReadFailureTests
{
    private const string Key = "orders/0123456789abcdef0123456789abcdef";

    public static TheoryData<Exception> ReadErrors => new()
    {
        new IOException($@"The device is not ready: 'C:\secret\{Key}'."),
        new UnauthorizedAccessException($@"Access to the path 'C:\secret\{Key}' is denied."),
        new NotSupportedException($"https://account.example/{Key}"),
    };

    [Theory]
    [MemberData(nameof(ReadErrors))]
    public async Task A_read_error_names_no_path_or_key(Exception failure)
    {
        var store = new EncryptedPictureStore(new BrokenStorage(failure), new EphemeralDataProtectionProvider(), NullLogger<EncryptedPictureStore>.Instance);

        var error = await Assert.ThrowsAsync<StorageException>(() => store.ReadAsync(Key, [1], CancellationToken.None));

        Assert.Null(error.InnerException);
        Assert.DoesNotContain("secret", error.ToString());
        Assert.DoesNotContain(Key[7..], error.ToString());
    }

    [Fact]
    public async Task Cancellation_during_a_read_stays_a_cancellation()
    {
        var store = new EncryptedPictureStore(new BrokenStorage(new OperationCanceledException()), new EphemeralDataProtectionProvider(), NullLogger<EncryptedPictureStore>.Instance);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.ReadAsync(Key, [1], CancellationToken.None));
    }

    /// <summary>Opens fine and fails while being read.</summary>
    private sealed class BrokenStorage(Exception failure) : IStorageService
    {
        public Task<Stream?> OpenReadAsync(string key, CancellationToken ct) => Task.FromResult<Stream?>(new BrokenStream(failure));

        public Task SaveAsync(string key, ReadOnlyMemory<byte> content, CancellationToken ct) => throw new NotSupportedException();

        public Task DeleteAsync(string key, CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<string>> ListOlderThanAsync(DateTimeOffset olderThan, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    private sealed class BrokenStream(Exception failure) : MemoryStream
    {
        public override Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken) =>
            Task.FromException(failure);
    }
}
