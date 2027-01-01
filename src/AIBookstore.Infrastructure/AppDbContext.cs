using AIBookstore.Application;
using AIBookstore.Application.Accounts;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace AIBookstore.Infrastructure
{
    public class AppDbContext : IdentityDbContext<IdentityUser<Guid>, IdentityRole<Guid>, Guid>
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
        {
        }

        public DbSet<Story> Stories { get; set; }
        public DbSet<ShopperProfile> ShopperProfiles => Set<ShopperProfile>();
        public DbSet<ChildProfile> ChildProfiles => Set<ChildProfile>();
        public DbSet<ConsentRecord> ConsentRecords => Set<ConsentRecord>();
        public DbSet<DeletionLedgerEntry> DeletionLedger => Set<DeletionLedgerEntry>();

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            builder.Entity<ShopperProfile>(e =>
            {
                e.HasKey(p => p.UserId);
                e.Property(p => p.UiCulture).HasMaxLength(10);
                e.HasOne<IdentityUser<Guid>>().WithOne()
                    .HasForeignKey<ShopperProfile>(p => p.UserId).OnDelete(DeleteBehavior.Cascade);
            });
            builder.Entity<ChildProfile>(e =>
            {
                e.Property(c => c.Wording).HasMaxLength(10);
                e.HasOne<IdentityUser<Guid>>().WithMany()
                    .HasForeignKey(c => c.OwnerId).OnDelete(DeleteBehavior.Cascade);
            });
            builder.Entity<ConsentRecord>(e =>
            {
                e.Property(c => c.Purpose).HasMaxLength(50);
                e.Property(c => c.NoticeVersion).HasMaxLength(20);
                e.HasOne<IdentityUser<Guid>>().WithMany()
                    .HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.Cascade);
            });
            // No foreign key: the entry outlives what it names.
            builder.Entity<DeletionLedgerEntry>().ToTable("DeletionLedger");
        }
    }
}
