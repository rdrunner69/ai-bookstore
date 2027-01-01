namespace AIBookstore.Application.Accounts;

/// <summary>Field encryption; one purpose per field.</summary>
public interface ISensitiveDataProtector
{
    string Protect(string purpose, string value);
    string Unprotect(string purpose, string value);
}

/// <summary>A child profile as its owner sees it.</summary>
public sealed record Child(Guid Id, string Nickname, int BirthYear, string Wording);

public enum ChildResult
{
    Ok,
    ConsentMissing,
    LimitReached,
    NotFound
}

public sealed record ConsentExport(string Purpose, string NoticeVersion, DateTime GivenAtUtc, DateTime? WithdrawnAtUtc);

public sealed record AccountData(
    string? DisplayName,
    string? UiCulture,
    IReadOnlyList<Child> Children,
    IReadOnlyList<ConsentExport> Consents);

/// <summary>Every operation is limited to the given owner; another owner's id is "not found".</summary>
public interface IFamilyService
{
    Task<IReadOnlyList<Child>> ListAsync(Guid ownerId);
    Task<bool> OwnsAsync(Guid ownerId, Guid childId);
    Task<bool> HasConsentAsync(Guid ownerId);
    Task<ChildResult> AddAsync(Guid ownerId, ChildInput input, bool consent);
    Task<ChildResult> UpdateAsync(Guid ownerId, Guid childId, ChildInput input);
    Task<ChildResult> DeleteAsync(Guid ownerId, Guid childId);

    /// <summary>Deletes the child profiles and records when consent ended.</summary>
    Task WithdrawConsentAsync(Guid ownerId);

    Task<string?> DisplayNameAsync(Guid userId);
    Task<string?> UiCultureAsync(Guid userId);
    Task SaveProfileAsync(Guid userId, string? displayName, string uiCulture);

    /// <summary>Changes the stored language, only if the user already has a profile.</summary>
    Task RememberCultureAsync(Guid userId, string uiCulture);

    Task<AccountData> ExportAsync(Guid userId);

    /// <summary>
    /// Marks all own data for deletion and adds the ledger entry. The caller deletes the user next,
    /// which saves everything in one step.
    /// </summary>
    Task StageAccountDeletionAsync(Guid userId);
}
