using AIBookstore.Application.Pictures;

namespace AIBookstore.Infrastructure.Tests;

// Issue #56, slice T4, test 18: one suite for every IStorageService. A Blob store will derive from it too.
public abstract class StorageServiceContract
{
    protected static readonly CancellationToken None = CancellationToken.None;

    protected abstract IStorageService Storage { get; }

    protected static string NewKey() => "orders/" + Guid.NewGuid().ToString("N");

    private async Task<byte[]?> Read(string key)
    {
        await using var stream = await Storage.OpenReadAsync(key, None);
        if (stream is null) return null;
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy);
        return copy.ToArray();
    }

    [Fact]
    public async Task Saved_bytes_come_back()
    {
        var key = NewKey();

        await Storage.SaveAsync(key, new byte[] { 1, 2, 3 }, None);

        Assert.Equal(new byte[] { 1, 2, 3 }, await Read(key));
    }

    [Fact]
    public async Task A_missing_file_reads_as_null() => Assert.Null(await Read(NewKey()));

    [Fact]
    public async Task An_existing_file_is_never_overwritten()
    {
        var key = NewKey();
        await Storage.SaveAsync(key, new byte[] { 1 }, None);

        await Assert.ThrowsAsync<StorageException>(() => Storage.SaveAsync(key, new byte[] { 2 }, None));

        Assert.Equal(new byte[] { 1 }, await Read(key));
    }

    // Test 17
    [Fact]
    public async Task Delete_is_idempotent()
    {
        var key = NewKey();
        await Storage.DeleteAsync(key, None); // before anything was ever stored
        await Storage.SaveAsync(key, new byte[] { 1 }, None);

        await Storage.DeleteAsync(key, None);
        await Storage.DeleteAsync(key, None);

        Assert.Null(await Read(key));
    }

    [Fact]
    public async Task Listing_returns_only_files_written_before_the_given_time()
    {
        Assert.Empty(await Storage.ListOlderThanAsync(DateTimeOffset.UtcNow.AddDays(1), None));
        var key = NewKey();
        await Storage.SaveAsync(key, new byte[] { 1 }, None);

        Assert.Equal(new[] { key }, await Storage.ListOlderThanAsync(DateTimeOffset.UtcNow.AddDays(1), None));
        Assert.Empty(await Storage.ListOlderThanAsync(DateTimeOffset.UtcNow.AddDays(-1), None));
    }

    // Test 14
    [Theory]
    [InlineData("")]
    [InlineData("orders/")]
    [InlineData("orders/../0123456789abcdef0123456789abcdef")]
    [InlineData("orders/0123456789abcdef0123456789abcdef/..")]
    [InlineData("../orders/0123456789abcdef0123456789abcdef")]
    [InlineData("/orders/0123456789abcdef0123456789abcdef")]
    [InlineData("orders\\0123456789abcdef0123456789abcdef")]
    [InlineData("orders/0123456789abcdef0123456789abcdef.jpg")]
    [InlineData("orders/0123456789abcdef0123456789abcdef\n")]
    [InlineData("orders/0123456789ABCDEF0123456789ABCDEF")]
    [InlineData("orders/lena")]
    [InlineData("C:\\Windows\\win.ini")]
    public async Task Any_other_key_is_refused_everywhere_without_being_repeated(string key)
    {
        var errors = new[]
        {
            await Assert.ThrowsAsync<ArgumentException>(() => Storage.SaveAsync(key, new byte[] { 1 }, None)),
            await Assert.ThrowsAsync<ArgumentException>(() => Storage.OpenReadAsync(key, None)),
            await Assert.ThrowsAsync<ArgumentException>(() => Storage.DeleteAsync(key, None)),
        };

        if (key.Length > 10) Assert.All(errors, e => Assert.DoesNotContain(key, e.Message));
    }
}
