using System.Text.RegularExpressions;
using AIBookstore.Application.Pictures;

namespace AIBookstore.Infrastructure.Pictures;

/// <summary>
/// Files below one root folder. Errors of the file system are replaced, because their messages
/// hold the path and with it the storage key. The root is checked by <see cref="StorageRoot"/>.
/// </summary>
public sealed partial class LocalFileStorageService(string root) : IStorageService
{
    private const string Folder = "orders";
    private const string TemporaryExtension = ".tmp";

    [GeneratedRegex(@"^orders/[0-9a-f]{32}\z", RegexOptions.CultureInvariant)]
    private static partial Regex KeyPattern();

    [GeneratedRegex(@"^[0-9a-f]{32}\z", RegexOptions.CultureInvariant)]
    private static partial Regex NamePattern();

    public async Task SaveAsync(string key, ReadOnlyMemory<byte> content, CancellationToken ct)
    {
        var path = PathOf(key);
        ct.ThrowIfCancellationRequested();
        var folder = Path.Combine(root, Folder);
        var temporary = Path.Combine(folder, Guid.NewGuid().ToString("N") + TemporaryExtension);
        try
        {
            Directory.CreateDirectory(folder);
            await using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, useAsync: true))
            {
                await file.WriteAsync(content, ct);
                file.Flush(flushToDisk: true); // before a database row points at it
            }

            File.Move(temporary, path, overwrite: false);
        }
        catch (Exception e) when (IsFileSystemError(e))
        {
            throw new StorageException("The file could not be saved.");
        }
        finally
        {
            TryDelete(temporary); // gone already after a successful move
        }
    }

    public Task<Stream?> OpenReadAsync(string key, CancellationToken ct)
    {
        var path = PathOf(key);
        ct.ThrowIfCancellationRequested();
        try
        {
            Stream file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 4096, useAsync: true);
            return Task.FromResult<Stream?>(file);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return Task.FromResult<Stream?>(null);
        }
        catch (Exception e) when (IsFileSystemError(e))
        {
            throw new StorageException("The file could not be opened.");
        }
    }

    public Task DeleteAsync(string key, CancellationToken ct)
    {
        var path = PathOf(key);
        ct.ThrowIfCancellationRequested();
        try
        {
            File.Delete(path);
        }
        catch (DirectoryNotFoundException)
        {
            // Nothing was ever stored.
        }
        catch (Exception e) when (IsFileSystemError(e))
        {
            throw new StorageException("The file could not be deleted.");
        }

        return Task.CompletedTask;
    }

    /// <summary>Also removes temporary files left by a crash, which no row can point to.</summary>
    public Task<IReadOnlyList<string>> ListOlderThanAsync(DateTimeOffset olderThan, CancellationToken ct)
    {
        var keys = new List<string>();
        var folder = new DirectoryInfo(Path.Combine(root, Folder));
        try
        {
            if (folder.Exists)
            {
                foreach (var file in folder.EnumerateFiles())
                {
                    ct.ThrowIfCancellationRequested();
                    if (file.LastWriteTimeUtc >= olderThan.UtcDateTime) continue;
                    if (NamePattern().IsMatch(file.Name)) keys.Add($"{Folder}/{file.Name}");
                    else if (file.Extension == TemporaryExtension && NamePattern().IsMatch(Path.GetFileNameWithoutExtension(file.Name)))
                        TryDelete(file.FullName);
                }
            }
        }
        catch (Exception e) when (IsFileSystemError(e))
        {
            throw new StorageException("The files could not be listed.");
        }

        return Task.FromResult<IReadOnlyList<string>>(keys);
    }

    private string PathOf(string key)
    {
        // The refused key is not repeated in the message.
        if (key is null || !KeyPattern().IsMatch(key)) throw new ArgumentException("Not a storage key.", nameof(key));
        return Path.Combine(root, Folder, key[(Folder.Length + 1)..]);
    }

    private static bool IsFileSystemError(Exception e) => e is IOException or UnauthorizedAccessException;

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (IsFileSystemError(e))
        {
            // Left for the next orphan listing.
        }
    }
}
