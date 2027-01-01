using AIBookstore.Application.Accounts;
using Microsoft.EntityFrameworkCore;

namespace AIBookstore.Infrastructure.Accounts;

public sealed class FamilyService(AppDbContext db, ISensitiveDataProtector protector, TimeProvider time)
    : IFamilyService
{
    public const string ChildPurpose = "child-profiles";
    public const string NoticeVersion = "2027-01-01";

    private const string NicknameField = "ChildProfile.Nickname";
    private const string DisplayNameField = "ShopperProfile.DisplayName";

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    public async Task<IReadOnlyList<Child>> ListAsync(Guid ownerId)
    {
        var rows = await db.ChildProfiles.AsNoTracking().Where(c => c.OwnerId == ownerId).ToListAsync();
        return rows
            .Select(c => new Child(c.Id, protector.Unprotect(NicknameField, c.Nickname), c.BirthYear, c.Wording))
            .OrderBy(c => c.Nickname, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public Task<bool> OwnsAsync(Guid ownerId, Guid childId) =>
        db.ChildProfiles.AnyAsync(c => c.Id == childId && c.OwnerId == ownerId);

    public Task<bool> HasConsentAsync(Guid ownerId) => ActiveConsents(ownerId).AnyAsync();

    public async Task<ChildResult> AddAsync(Guid ownerId, ChildInput input, bool consent)
    {
        var consented = await HasConsentAsync(ownerId);
        if (!consented && !consent) return ChildResult.ConsentMissing;
        if (await db.ChildProfiles.CountAsync(c => c.OwnerId == ownerId) >= ChildProfileRules.MaxChildren)
        {
            return ChildResult.LimitReached;
        }

        if (!consented)
        {
            db.ConsentRecords.Add(new ConsentRecord
            {
                Id = Guid.NewGuid(), UserId = ownerId, Purpose = ChildPurpose,
                NoticeVersion = NoticeVersion, GivenAtUtc = Now
            });
        }

        db.ChildProfiles.Add(new ChildProfile
        {
            Id = Guid.NewGuid(), OwnerId = ownerId,
            Nickname = protector.Protect(NicknameField, input.Nickname),
            BirthYear = input.BirthYear, Wording = input.Wording
        });
        await db.SaveChangesAsync();
        return ChildResult.Ok;
    }

    public async Task<ChildResult> UpdateAsync(Guid ownerId, Guid childId, ChildInput input)
    {
        var child = await Find(ownerId, childId);
        if (child is null) return ChildResult.NotFound;

        child.Nickname = protector.Protect(NicknameField, input.Nickname);
        child.BirthYear = input.BirthYear;
        child.Wording = input.Wording;
        await db.SaveChangesAsync();
        return ChildResult.Ok;
    }

    public async Task<ChildResult> DeleteAsync(Guid ownerId, Guid childId)
    {
        var child = await Find(ownerId, childId);
        if (child is null) return ChildResult.NotFound;

        db.ChildProfiles.Remove(child);
        Record(child.Id);
        await db.SaveChangesAsync();
        return ChildResult.Ok;
    }

    public async Task WithdrawConsentAsync(Guid ownerId)
    {
        foreach (var consent in await ActiveConsents(ownerId).ToListAsync()) consent.WithdrawnAtUtc = Now;
        foreach (var child in await db.ChildProfiles.Where(c => c.OwnerId == ownerId).ToListAsync())
        {
            db.ChildProfiles.Remove(child);
            Record(child.Id);
        }

        await db.SaveChangesAsync();
    }

    public async Task<string?> DisplayNameAsync(Guid userId)
    {
        var profile = await db.ShopperProfiles.AsNoTracking().SingleOrDefaultAsync(p => p.UserId == userId);
        return profile?.DisplayName is null ? null : protector.Unprotect(DisplayNameField, profile.DisplayName);
    }

    public Task<string?> UiCultureAsync(Guid userId) => db.ShopperProfiles
        .Where(p => p.UserId == userId).Select(p => (string?)p.UiCulture).SingleOrDefaultAsync();

    public async Task SaveProfileAsync(Guid userId, string? displayName, string uiCulture)
    {
        var profile = await db.ShopperProfiles.SingleOrDefaultAsync(p => p.UserId == userId);
        if (profile is null) db.ShopperProfiles.Add(profile = new ShopperProfile { UserId = userId });

        profile.UiCulture = uiCulture;
        profile.DisplayName = string.IsNullOrEmpty(displayName)
            ? null
            : protector.Protect(DisplayNameField, displayName);
        await db.SaveChangesAsync();
    }

    public async Task RememberCultureAsync(Guid userId, string uiCulture)
    {
        var profile = await db.ShopperProfiles.SingleOrDefaultAsync(p => p.UserId == userId);
        if (profile is null) return;

        profile.UiCulture = uiCulture;
        await db.SaveChangesAsync();
    }

    public async Task<AccountData> ExportAsync(Guid userId)
    {
        var consents = await db.ConsentRecords.AsNoTracking().Where(c => c.UserId == userId)
            .Select(c => new ConsentExport(c.Purpose, c.NoticeVersion, c.GivenAtUtc, c.WithdrawnAtUtc))
            .ToListAsync();
        return new AccountData(
            await DisplayNameAsync(userId), await UiCultureAsync(userId), await ListAsync(userId), consents);
    }

    public async Task StageAccountDeletionAsync(Guid userId)
    {
        db.ChildProfiles.RemoveRange(await db.ChildProfiles.Where(c => c.OwnerId == userId).ToListAsync());
        db.ConsentRecords.RemoveRange(await db.ConsentRecords.Where(c => c.UserId == userId).ToListAsync());
        db.ShopperProfiles.RemoveRange(await db.ShopperProfiles.Where(p => p.UserId == userId).ToListAsync());
        Record(userId);
    }

    private IQueryable<ConsentRecord> ActiveConsents(Guid ownerId) => db.ConsentRecords
        .Where(c => c.UserId == ownerId && c.Purpose == ChildPurpose && c.WithdrawnAtUtc == null);

    private Task<ChildProfile?> Find(Guid ownerId, Guid childId) =>
        db.ChildProfiles.SingleOrDefaultAsync(c => c.Id == childId && c.OwnerId == ownerId);

    private void Record(Guid subjectId) => db.DeletionLedger.Add(
        new DeletionLedgerEntry { Id = Guid.NewGuid(), SubjectId = subjectId, DeletedAtUtc = Now });
}
