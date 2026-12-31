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

    private AppDbContext NewContext() => new AppDbContext(_options);

    private async Task ResetDatabaseAsync()
    {
        using var context = NewContext();
        await context.Database.EnsureDeletedAsync();
        await context.Database.EnsureCreatedAsync();
    }

    // T2
    [Fact]
    public async Task AddAsync_NewStory_IsSavedToDatabase()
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

    // T3
    [Fact]
    public async Task GetByIdAsync_MissingId_ReturnsNull()
    {
        // Arrange
        var repository = new EfStoryRepository(new AppDbContext(_options));

        // Act
        var result = await repository.GetByIdAsync(1);

        // Assert
        Assert.Null(result);
    }

    // T4
    [Fact]
    public async Task ListAsync_NullOrEmptyAgeGroup_ReturnsAllStories()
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

    // T5
    [Fact]
    public async Task ListAsync_AgeGroupFilter_ReturnsOnlyMatchingStories()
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

    // T6
    [Fact]
    public async Task SearchAsync_Term_MatchesTitleTagsAndBodyPreview()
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

    // T7
    [Fact]
    public async Task SearchAsync_UnknownOrEmptyTerm_ReturnsNoneOrAllStories()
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

    // T8
    [Fact]
    public async Task UpdateAsync_ChangedStory_SavesNewValues()
    {
        // Arrange
        await ResetDatabaseAsync();
        var repository = new EfStoryRepository(NewContext());
        await repository.AddAsync(new Story { Id = 1, Title = "Original Title", AgeGroup = "preschool" });

        // Act: Load tracked entity, modify, then UpdateAsync
        var story = await repository.GetByIdAsync(1);
        story!.Title = "Updated Title";
        story.AgeGroup = "class1-4";
        await repository.UpdateAsync(story);

        // Assert: Verify through fresh context
        using var context = NewContext();
        var updated = await context.Stories.FindAsync(1);
        Assert.NotNull(updated);
        Assert.Equal("Updated Title", updated.Title);
        Assert.Equal("class1-4", updated.AgeGroup);
    }

    // T9
    [Fact]
    public async Task DeleteAsync_ExistingId_RemovesOnlyThatStory()
    {
        // Arrange
        await ResetDatabaseAsync();
        var repository = new EfStoryRepository(NewContext());
        await repository.AddAsync(new Story { Id = 1, Title = "To Delete", AgeGroup = "preschool" });
        await repository.AddAsync(new Story { Id = 2, Title = "To Keep", AgeGroup = "class1-4" });

        // Act
        await repository.DeleteAsync(1);

        // Assert: Verify deletion through fresh context
        using var context = new AppDbContext(_options);
        var deleted = await context.Stories.FindAsync(1);
        Assert.Null(deleted);

        var kept = await context.Stories.FindAsync(2);
        Assert.NotNull(kept);
        Assert.Equal("To Keep", kept.Title);
    }

    // T10
    [Fact]
    public async Task DeleteAsync_MissingId_KeepsAllStoriesWithoutThrowing()
    {
        // Arrange
        await ResetDatabaseAsync();
        var repository = new EfStoryRepository(NewContext());
        await repository.AddAsync(new Story { Id = 1, Title = "Story One", AgeGroup = "preschool" });
        await repository.AddAsync(new Story { Id = 2, Title = "Story Two", AgeGroup = "class1-4" });

        // Act: Delete with missing id
        await repository.DeleteAsync(999);

        // Assert: No exception thrown, stories remain
        var count = await repository.CountAsync();
        Assert.Equal(2, count);

        using var context = new AppDbContext(_options);
        var story1 = await context.Stories.FindAsync(1);
        Assert.NotNull(story1);
        Assert.Equal("Story One", story1.Title);

        var story2 = await context.Stories.FindAsync(2);
        Assert.NotNull(story2);
        Assert.Equal("Story Two", story2.Title);
    }

    // T11
    [Fact]
    public async Task CountAsync_BeforeAndAfterAdding_ReturnsNumberOfStories()
    {
        // Act & Assert: Count starts at zero
        await ResetDatabaseAsync();
        var repository = new EfStoryRepository(NewContext());
        var initialCount = await repository.CountAsync();
        Assert.Equal(0, initialCount);

        // Act: Add stories
        await repository.AddAsync(new Story { Id = 1, Title = "Story A", AgeGroup = "preschool" });
        await repository.AddAsync(new Story { Id = 2, Title = "Story B", AgeGroup = "class1-4" });
        await repository.AddAsync(new Story { Id = 3, Title = "Story C", AgeGroup = "young-adult" });

        // Assert: Count reflects added stories
        var finalCount = await repository.CountAsync();
        Assert.Equal(3, finalCount);
    }

    // Issue #11
    [Fact]
    public async Task GetByIdAsync_ExistingId_ReturnsStoredStory()
    {
        // Arrange
        await ResetDatabaseAsync();
        var repository = new EfStoryRepository(NewContext());
        
        var story = new Story
        {
            Id = 1,
            Folder = "test-folder",
            AgeGroup = "class1-4",
            Title = "Test Story Title",
            Tags = "tag1,tag2,tag3",
            WordCount = 1500,
            FilePath = "path/to/story.txt",
            BodyPreview = "This is a preview of the story content.",
            CreatedAt = new DateTime(2024, 5, 15, 10, 30, 0)
        };
        
        await repository.AddAsync(story);

        // Act
        var result = await repository.GetByIdAsync(1);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(1, result.Id);
        Assert.Equal("test-folder", result.Folder);
        Assert.Equal("class1-4", result.AgeGroup);
        Assert.Equal("Test Story Title", result.Title);
        Assert.Equal("tag1,tag2,tag3", result.Tags);
        Assert.Equal(1500, result.WordCount);
        Assert.Equal("path/to/story.txt", result.FilePath);
        Assert.Equal("This is a preview of the story content.", result.BodyPreview);
        Assert.Equal(new DateTime(2024, 5, 15, 10, 30, 0), result.CreatedAt);
    }
}