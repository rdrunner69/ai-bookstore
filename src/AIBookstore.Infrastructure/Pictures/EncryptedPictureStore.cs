using System.Security.Cryptography;
using System.Text;
using AIBookstore.Application.Pictures;
using Microsoft.AspNetCore.DataProtection;

namespace AIBookstore.Infrastructure.Pictures;

/// <summary>
/// AES-256-GCM with a random data key per file, wrapped with Data Protection and kept on the database row.
/// The storage key is authenticated data, so a file moved under another name does not open.
/// File layout: version (1 byte), nonce (12), tag (16), ciphertext.
/// </summary>
public sealed class EncryptedPictureStore(IStorageService storage, IDataProtectionProvider protection) : IPictureStore
{
    private const byte Version = 1;
    private const int KeyBytes = 32;
    private const int NonceBytes = 12;
    private const int TagBytes = 16;
    private const int HeaderBytes = 1 + NonceBytes + TagBytes;

    private readonly IDataProtector _wrapper = protection.CreateProtector("AIBookstore.File", "order-picture");

    public async Task<StoredPicture> SaveAsync(ReadOnlyMemory<byte> picture, CancellationToken ct)
    {
        var storageKey = "orders/" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        var dataKey = RandomNumberGenerator.GetBytes(KeyBytes);
        try
        {
            var file = Encrypt(picture.Span, dataKey, storageKey);

            // Wrapped first: if the key ring fails, no file is left behind.
            var wrappedKey = _wrapper.Protect(dataKey);
            await storage.SaveAsync(storageKey, file, ct);
            return new StoredPicture(storageKey, wrappedKey);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(dataKey);
        }
    }

    private static byte[] Encrypt(ReadOnlySpan<byte> picture, byte[] dataKey, string storageKey)
    {
        var file = new byte[HeaderBytes + picture.Length];
        file[0] = Version;
        var nonce = file.AsSpan(1, NonceBytes);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(dataKey, TagBytes);
        aes.Encrypt(nonce, picture, file.AsSpan(HeaderBytes), file.AsSpan(1 + NonceBytes, TagBytes), Encoding.UTF8.GetBytes(storageKey));
        return file;
    }

    public async Task<PictureReadResult> ReadAsync(string storageKey, byte[] wrappedKey, CancellationToken ct)
    {
        byte[] file;
        await using (var stream = await storage.OpenReadAsync(storageKey, ct))
        {
            if (stream is null) return new PictureReadResult(PictureReadStatus.Missing, null);
            using var copy = new MemoryStream();
            await stream.CopyToAsync(copy, ct);
            file = copy.ToArray();
        }

        var unreadable = new PictureReadResult(PictureReadStatus.Unreadable, null);
        if (file.Length < HeaderBytes || file[0] != Version) return unreadable;

        byte[]? dataKey = null;
        try
        {
            dataKey = _wrapper.Unprotect(wrappedKey);
            if (dataKey.Length != KeyBytes) return unreadable;
            var picture = new byte[file.Length - HeaderBytes];
            using var aes = new AesGcm(dataKey, TagBytes);
            aes.Decrypt(file.AsSpan(1, NonceBytes), file.AsSpan(HeaderBytes), file.AsSpan(1 + NonceBytes, TagBytes), picture,
                Encoding.UTF8.GetBytes(storageKey));
            return new PictureReadResult(PictureReadStatus.Ok, picture);
        }
        catch (CryptographicException)
        {
            return unreadable;
        }
        finally
        {
            if (dataKey is not null) CryptographicOperations.ZeroMemory(dataKey);
        }
    }

    public Task DeleteAsync(string storageKey, CancellationToken ct) => storage.DeleteAsync(storageKey, ct);
}
