using Microsoft.AspNetCore.Identity;

namespace AIBookstore.Web.Accounts;

public sealed record MailOutbox(string Path);

/// <summary>Development only. Writes each mail to a file; nothing goes to a log.</summary>
public sealed class OutboxEmailSender(MailOutbox outbox) : IEmailSender<IdentityUser<Guid>>
{
    public Task SendConfirmationLinkAsync(IdentityUser<Guid> user, string email, string confirmationLink) =>
        Write(email, confirmationLink);

    public Task SendPasswordResetLinkAsync(IdentityUser<Guid> user, string email, string resetLink) =>
        Write(email, resetLink);

    public Task SendPasswordResetCodeAsync(IdentityUser<Guid> user, string email, string resetCode) =>
        Write(email, resetCode);

    private async Task Write(string email, string content)
    {
        Directory.CreateDirectory(outbox.Path);
        // No address in the file name.
        var file = System.IO.Path.Combine(outbox.Path, $"{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(file, $"To: {email}{Environment.NewLine}{Environment.NewLine}{content}{Environment.NewLine}");
    }
}

/// <summary>Outside Development, until real mail delivery exists: registration reports a failure.</summary>
public sealed class UnavailableEmailSender : IEmailSender<IdentityUser<Guid>>
{
    public Task SendConfirmationLinkAsync(IdentityUser<Guid> user, string email, string confirmationLink) => Fail();

    public Task SendPasswordResetLinkAsync(IdentityUser<Guid> user, string email, string resetLink) => Fail();

    public Task SendPasswordResetCodeAsync(IdentityUser<Guid> user, string email, string resetCode) => Fail();

    private static Task Fail() => throw new InvalidOperationException("No mail delivery is configured.");
}
