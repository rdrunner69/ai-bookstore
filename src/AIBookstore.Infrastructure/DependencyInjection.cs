using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using AIBookstore.Application;
using AIBookstore.Application.Logging;
using AIBookstore.Application.Stories;
using AIBookstore.Infrastructure.Logging;
using AIBookstore.Infrastructure.Stories;

namespace AIBookstore.Infrastructure
{
    public static class DependencyInjection
    {
        public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString)
        {
            services.AddOutboundLogging();

            services.AddDbContext<AppDbContext>((sp, options) => options
                .UseSqlServer(connectionString)
                .AddInterceptors(sp.GetRequiredService<OutboundDbInterceptor>()));
            
            services.AddScoped<IStoryRepository, EfStoryRepository>();
            
            return services;
        }

        /// <summary>File-based story catalog. Needs no database.</summary>
        public static IServiceCollection AddStoryCatalog(
            this IServiceCollection services,
            string libraryPath,
            string? templatePath = null,
            bool allowDrafts = false)
        {
            // Registers ILogService<>; safe to call more than once.
            services.AddOutboundLogging();

            services.AddSingleton<IStorySearch, StorySearch>();
            services.AddSingleton<IStoryCatalog>(sp =>
            {
                var log = sp.GetRequiredService<ILogService<FileStoryCatalog>>();
                var library = new FileStoryCatalog(libraryPath, log, allowDrafts);
                return templatePath is null
                    ? library
                    : new TemplateStoryCatalog(library, new FileStoryCatalog(templatePath, log, allowDrafts));
            });

            return services;
        }
    }
}