using AIBookstore.Application.Accounts;

namespace AIBookstore.Web.Models;

// Errors are already translated, except where a view is given a code. Passwords are never kept.

public sealed record RegisterViewModel(string Email, IReadOnlyList<string> Errors);

public sealed record LoginViewModel(string Email, string? ReturnUrl, bool Failed = false, bool Locked = false);

public sealed record AccountViewModel(string Email, string DisplayName, string? ErrorKey = null);

public sealed record ChildrenViewModel(
    IReadOnlyList<Child> Children, bool HasConsent, int CurrentYear, string? ErrorKey = null);
