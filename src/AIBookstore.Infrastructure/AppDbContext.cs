using Microsoft.EntityFrameworkCore;
using AIBookstore.Application;

namespace AIBookstore.Infrastructure
{
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
        {
        }

        public DbSet<Story> Stories { get; set; }
    }
}