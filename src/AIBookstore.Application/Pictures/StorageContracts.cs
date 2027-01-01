namespace AIBookstore.Application.Pictures;

/// <summary>
/// A file store for opaque bytes under keys of the form <c>orders/{32 hex digits}</c>; anything else is refused.
/// It knows nothing of pictures or encryption, which sit above it in <see cref="IPictureStore"/>.
/// Failures are <see cref="StorageException"/>, which never names a key or path.
/// </summary>
public interface IStorageService
{
    /// <summary>Writes a new file. An existing key is never overwritten, and a failed save leaves nothing.</summary>
    Task SaveAsync(string key, ReadOnlyMemory<byte> content, CancellationToken ct);

    /// <summary>Null when there is no such file.</summary>
    Task<Stream?> OpenReadAsync(string key, CancellationToken ct);

    /// <summary>Deleting a missing file is not an error.</summary>
    Task DeleteAsync(string key, CancellationToken ct);

    /// <summary>Keys last written before the given time, for the removal of orphans.</summary>
    Task<IReadOnlyList<string>> ListOlderThanAsync(DateTimeOffset olderThan, CancellationToken ct);
}

public sealed class StorageException(string message) : Exception(message);

/// <summary>What the database row keeps to find and open a stored picture. Never log either value.</summary>
public sealed record StoredPicture(string StorageKey, byte[] WrappedKey)
{
    public override string ToString() => nameof(StoredPicture);
}

public enum PictureReadStatus
{
    Ok,
    Missing,
    /// <summary>Altered, swapped, or the key cannot be unwrapped. Nothing is returned in its place.</summary>
    Unreadable,
}

public sealed record PictureReadResult(PictureReadStatus Status, byte[]? Bytes);

/// <summary>Stores pictures encrypted, one data key per file.</summary>
public interface IPictureStore
{
    Task<StoredPicture> SaveAsync(ReadOnlyMemory<byte> picture, CancellationToken ct);

    Task<PictureReadResult> ReadAsync(string storageKey, byte[] wrappedKey, CancellationToken ct);

    Task DeleteAsync(string storageKey, CancellationToken ct);
}
