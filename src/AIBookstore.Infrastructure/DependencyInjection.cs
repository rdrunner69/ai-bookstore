using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using AIBookstore.Application;
using AIBookstore.Infrastructure.Logging;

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
    }
}