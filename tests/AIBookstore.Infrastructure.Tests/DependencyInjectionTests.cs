using System;
using AIBookstore.Application;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AIBookstore.Infrastructure.Tests
{
    public class DependencyInjectionTests
    {
        [Fact]
        // Issue #11
        public void AddInfrastructure_RegistersIStoryRepositoryAsEfStoryRepository()
        {
            // Arrange
            var services = new ServiceCollection();
            services.AddInfrastructure("Data Source=:memory:");

            // Act
            var serviceProvider = services.BuildServiceProvider();
            var repository = serviceProvider.GetService<IStoryRepository>();

            // Assert
            Assert.NotNull(repository);
            Assert.IsType<EfStoryRepository>(repository);
        }

        [Fact]
        // Issue #11
        public void AddInfrastructure_SameInstance_WithinScope()
        {
            // Arrange
            var services = new ServiceCollection();
            services.AddInfrastructure("Data Source=:memory:");

            // Act
            var serviceProvider = services.BuildServiceProvider();
            using var scope = serviceProvider.CreateScope();
            var repository1 = scope.ServiceProvider.GetService<IStoryRepository>();
            var repository2 = scope.ServiceProvider.GetService<IStoryRepository>();

            // Assert
            Assert.NotNull(repository1);
            Assert.Same(repository1, repository2);
        }

        [Fact]
        // Issue #11
        public void AddInfrastructure_DifferentInstances_BetweenScopes()
        {
            // Arrange
            var services = new ServiceCollection();
            services.AddInfrastructure("Data Source=:memory:");

            // Act
            var serviceProvider = services.BuildServiceProvider();
            using var scope1 = serviceProvider.CreateScope();
            var repository1 = scope1.ServiceProvider.GetService<IStoryRepository>();
            
            using var scope2 = serviceProvider.CreateScope();
            var repository2 = scope2.ServiceProvider.GetService<IStoryRepository>();

            // Assert
            Assert.NotNull(repository1);
            Assert.NotNull(repository2);
            Assert.NotSame(repository1, repository2);
        }
    }
}