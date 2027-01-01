using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;

namespace AIBookstore.Web.Accounts;

public sealed class LocalizedIdentityErrorDescriber(IStringLocalizer<Account> text) : IdentityErrorDescriber
{
    private IdentityError Error(string code, params object[] args) =>
        new() { Code = code, Description = text["Identity_" + code, args] };

    private IdentityError Generic(string code) => new() { Code = code, Description = text["Identity_DefaultError"] };

    public override IdentityError DefaultError() => Error(nameof(DefaultError));
    public override IdentityError ConcurrencyFailure() => Generic(nameof(ConcurrencyFailure));
    public override IdentityError InvalidToken() => Generic(nameof(InvalidToken));
    public override IdentityError PasswordMismatch() => Generic(nameof(PasswordMismatch));
    public override IdentityError InvalidEmail(string? email) => Error(nameof(InvalidEmail));
    public override IdentityError InvalidUserName(string? userName) => Error(nameof(InvalidEmail));
    public override IdentityError DuplicateEmail(string email) => Generic(nameof(DuplicateEmail));
    public override IdentityError DuplicateUserName(string userName) => Generic(nameof(DuplicateUserName));
    public override IdentityError PasswordTooShort(int length) => Error(nameof(PasswordTooShort), length);
    public override IdentityError PasswordRequiresDigit() => Error(nameof(PasswordRequiresDigit));
    public override IdentityError PasswordRequiresLower() => Error(nameof(PasswordRequiresLower));
    public override IdentityError PasswordRequiresUpper() => Error(nameof(PasswordRequiresUpper));
    public override IdentityError PasswordRequiresNonAlphanumeric() => Error(nameof(PasswordRequiresNonAlphanumeric));
    public override IdentityError PasswordRequiresUniqueChars(int uniqueChars) =>
        Error(nameof(PasswordRequiresUniqueChars), uniqueChars);
}
