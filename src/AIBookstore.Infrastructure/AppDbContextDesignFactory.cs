using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace AIBookstore.Infrastructure;

/// <summary>Used by "dotnet ef" only. Adding a migration does not connect to a server.</summary>
internal sealed class AppDbContextDesignFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__Default");
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(string.IsNullOrWhiteSpace(connection)
                ? "Server=unused.invalid;Database=aibookstore;Integrated Security=true"
                : connection);
        return new AppDbContext(options.Options);
    }
}
