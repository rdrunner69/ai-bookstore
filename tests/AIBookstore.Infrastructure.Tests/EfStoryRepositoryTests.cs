using System;
using System.Linq;
using System.Threading.Tasks;
using AIBookstore.Application;
using AIBookstore.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace AIBookstore.Infrastructure.Tests;

public class EfStoryRepositoryTests
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<AppDbContext> _options;

    public EfStoryRepositoryTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        using var ctx = new AppDbContext(_options);
        ctx.Database.EnsureCreated();
    }

    [Fact]
    public async Task T2_AddAsync_Persists_WithFreshContext()
    {
        // Arrange
        var repository = new EfStoryRepository(new AppDbContext(_options));

        var story = new Story { Id = 1, Title = "Test Story", AgeGroup = "preschool" };

        // Act
        await repository.AddAsync(story);

        // Assert
        using var context = new AppDbContext(_options);
        var result = await context.Stories.FindAsync(1);
        Assert.NotNull(result);
        Assert.Equal("Test Story", result.Title);
    }

    [Fact]
    public async Task T3_GetByIdAsync_Returns_Story_Null_For_Missing_Id()
    {
        // Arrange
        var repository = new EfStoryRepository(new AppDbContext(_options));

        // Act
        var result = await repository.GetByIdAsync(1);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task T4_ListAsync_With_Null_And_Empty_Returns_All()
    {
        // Arrange
        var repository = new EfStoryRepository(new AppDbContext(_options));

        await repository.AddAsync(new Story { Id = 1, Title = "A", AgeGroup = "preschool" });
        await repository.AddAsync(new Story { Id = 2, Title = "B", AgeGroup = "class1-4" });

        // Act & Assert for null
        var result1 = await repository.ListAsync(null);
        Assert.Equal(2, result1.Count());

        // Act & Assert for empty string
        var result2 = await repository.ListAsync("");
        Assert.Equal(2, result2.Count());
    }

    [Fact]
    public async Task T5_ListAsync_AgeGroup_Returns_Matches_Empty_For_Unknown_Group()
    {
        // Arrange
        var repository = new EfStoryRepository(new AppDbContext(_options));

        await repository.AddAsync(new Story { Id = 1, Title = "A", AgeGroup = "preschool" });
        await repository.AddAsync(new Story { Id = 2, Title = "B", AgeGroup = "class1-4" });

        // Act & Assert for matching group
        var result1 = await repository.ListAsync("preschool");
        var only = Assert.Single(result1);
        Assert.Equal("A", only.Title);

        // Act & Assert for unknown group
        var result2 = await repository.ListAsync("unknown");
        Assert.Empty(result2);
    }

    [Fact]
    public async Task T6_SearchAsync_Matches_Title_Tags_And_BodyPreview()
    {
        // Arrange
        var repository = new EfStoryRepository(new AppDbContext(_options));

        await repository.AddAsync(new Story { Id = 1, Title = "Magic Story", AgeGroup = "preschool", Tags = "magic,fantasy", BodyPreview = "Once upon a time" });
        await repository.AddAsync(new Story { Id = 2, Title = "Science Story", AgeGroup = "class1-4", Tags = "science,experiment", BodyPreview = "In a lab" });

        // Act & Assert for title match
        var result1 = await repository.SearchAsync("Magic");
        var only1 = Assert.Single(result1);
        Assert.Equal("Magic Story", only1.Title);

        // Act & Assert for tags match
        var result2 = await repository.SearchAsync("science");
        var only2 = Assert.Single(result2);
        Assert.Equal("Science Story", only2.Title);

        // Act & Assert for body preview match
        var result3 = await repository.SearchAsync("lab");
        var only3 = Assert.Single(result3);
        Assert.Equal("Science Story", only3.Title);
    }

    [Fact]
    public async Task T7_SearchAsync_No_Match_Returns_Empty_Empty_String_Returns_All()
    {
        // Arrange
        var repository = new EfStoryRepository(new AppDbContext(_options));

        await repository.AddAsync(new Story { Id = 1, Title = "A", AgeGroup = "preschool" });
        await repository.AddAsync(new Story { Id = 2, Title = "B", AgeGroup = "class1-4" });

        // Act & Assert for no match
        var result1 = await repository.SearchAsync("nonexistent");
        Assert.Empty(result1);

        // Act & Assert for empty string
        var result2 = await repository.SearchAsync("");
        Assert.Equal(2, result2.Count());
    }
}