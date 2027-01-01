namespace AIBookstore.Application.Accounts;

// Design section 2. Encrypted fields hold ciphertext only.

public sealed class ShopperProfile
{
    public Guid UserId { get; set; }
    public string UiCulture { get; set; } = "";

    /// <summary>Encrypted, optional.</summary>
    public string? DisplayName { get; set; }
}

/// <summary>Deliberately minimal: no birthday, surname, photo or school.</summary>
public sealed class ChildProfile
{
    public Guid Id { get; set; }
    public Guid OwnerId { get; set; }

    /// <summary>Encrypted.</summary>
    public string Nickname { get; set; } = "";

    public int BirthYear { get; set; }
    public string Wording { get; set; } = "";
}

public sealed class ConsentRecord
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Purpose { get; set; } = "";
    public string NoticeVersion { get; set; } = "";
    public DateTime GivenAtUtc { get; set; }
    public DateTime? WithdrawnAtUtc { get; set; }
}

/// <summary>Re-applied after a database restore, so it holds ids and a date only.</summary>
public sealed class DeletionLedgerEntry
{
    public Guid Id { get; set; }
    public Guid SubjectId { get; set; }
    public DateTime DeletedAtUtc { get; set; }
}
