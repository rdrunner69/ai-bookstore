using AIBookstore.Application.Accounts;
using AIBookstore.Infrastructure;
using AIBookstore.Infrastructure.Accounts;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;

namespace AIBookstore.Web.Accounts;

/// <summary>Accounts need a database; without a connection string their pages are off.</summary>
public sealed record AccountsFeature(bool Enabled);

public static class AccountsSetup
{
    public static IServiceCollection AddAccounts(
        this IServiceCollection services, IConfiguration config, bool development, string? connectionString)
    {
        var enabled = !string.IsNullOrWhiteSpace(connectionString);
        services.AddSingleton(new AccountsFeature(enabled));
        if (!enabled) return services;

        services.AddInfrastructure(connectionString!);

        var protection = services.AddDataProtection().SetApplicationName("AIBookstore");
        var keys = config["DataProtection:KeyPath"];
        if (!string.IsNullOrWhiteSpace(keys)) protection.PersistKeysToFileSystem(new DirectoryInfo(keys));

        services.AddIdentity<IdentityUser<Guid>, IdentityRole<Guid>>(o =>
            {
                o.SignIn.RequireConfirmedEmail = true;
                o.User.RequireUniqueEmail = true;
                // The address is the user name, so any character an address may hold is allowed.
                o.User.AllowedUserNameCharacters = "";
                o.Password.RequiredLength = 10;
                o.Lockout.MaxFailedAccessAttempts = 5;
                o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders()
            .AddErrorDescriber<LocalizedIdentityErrorDescriber>();

        services.ConfigureApplicationCookie(o =>
        {
            o.LoginPath = "/account/login";
            o.AccessDeniedPath = "/account/login";
            o.Cookie.HttpOnly = true;
            o.Cookie.SameSite = SameSiteMode.Lax;
            o.Cookie.SecurePolicy = development ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
        });

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<ISensitiveDataProtector, DataProtectionFieldProtector>();
        services.AddScoped<IFamilyService, FamilyService>();

        // Local use only: mails become files outside the repository. There is no real sender yet.
        if (development)
        {
            var outbox = config["Mail:OutboxPath"];
            if (string.IsNullOrWhiteSpace(outbox))
            {
                outbox = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AIBookstore", "outbox");
            }

            services.AddSingleton(new MailOutbox(Path.GetFullPath(outbox)));
            services.AddSingleton<IEmailSender<IdentityUser<Guid>>, OutboxEmailSender>();
        }
        else
        {
            services.AddSingleton<IEmailSender<IdentityUser<Guid>>, UnavailableEmailSender>();
        }

        return services;
    }
}
