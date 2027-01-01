using AIBookstore.Application.Pictures;
using Microsoft.Extensions.DependencyInjection;

namespace AIBookstore.Web.Tests;

// Issue #56, slices T3 and T4: the site registers them together with accounts.
public class PictureStorageStartupTests
{
    private static WebTestHost WithAccounts(params (string Key, string Value)[] settings) => WebTestHost.Start("Normal", b =>
    {
        // Only switches accounts on; nothing here talks to SQL Server.
        b.UseSetting("ConnectionStrings:Default", "Server=unused.invalid;Database=aibookstore;Integrated Security=true");
        foreach (var (key, value) in settings) b.UseSetting(key, value);
    });

    [Fact]
    public void With_accounts_the_picture_services_are_there()
    {
        using var host = WithAccounts();

        Assert.NotNull(host.Services.GetService<IPictureProcessor>());
        Assert.NotNull(host.Services.GetService<IPictureStore>());
    }

    [Fact]
    public void Startup_refuses_a_storage_root_inside_the_repository()
    {
        var inside = Path.Combine(AppContext.BaseDirectory, "uploads");

        var error = Assert.ThrowsAny<Exception>(() =>
        {
            using var host = WithAccounts(("Storage:LocalRoot", inside));
            _ = host.Services;
        });

        Assert.Contains("Storage:LocalRoot", error.ToString());
    }

    [Fact]
    public void Without_accounts_there_is_no_picture_store()
    {
        using var host = WebTestHost.Start("Normal", _ => { });

        Assert.Null(host.Services.GetService<IPictureStore>());
    }
}
