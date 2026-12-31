using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using AIBookstore.Application;

namespace AIBookstore.Infrastructure
{
    public static class DependencyInjection
    {
        public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString)
        {
            services.AddDbContext<AppDbContext>(options =>
                options.UseSqlServer(connectionString));
            
            services.AddScoped<IStoryRepository, EfStoryRepository>();
            
            return services;
        }
    }
}