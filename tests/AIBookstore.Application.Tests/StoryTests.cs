using System;
using Xunit;

namespace AIBookstore.Application.Tests
{
    public class StoryTests
    {
        [Fact]
        // Issue #11
        public void NewStory_AllProperties_AreAssignedAndKept()
        {
            // Arrange
            var story = new Story
            {
                Id = 42,
                Folder = "test-folder",
                AgeGroup = "class1-4",
                Title = "Test Story Title",
                Tags = "tag1,tag2,tag3",
                WordCount = 1500,
                FilePath = "path/to/story.txt",
                BodyPreview = "This is a preview of the story content.",
                CreatedAt = new DateTime(2024, 5, 15, 10, 30, 0)
            };

            // Act & Assert
            Assert.Equal(42, story.Id);
            Assert.Equal("test-folder", story.Folder);
            Assert.Equal("class1-4", story.AgeGroup);
            Assert.Equal("Test Story Title", story.Title);
            Assert.Equal("tag1,tag2,tag3", story.Tags);
            Assert.Equal(1500, story.WordCount);
            Assert.Equal("path/to/story.txt", story.FilePath);
            Assert.Equal("This is a preview of the story content.", story.BodyPreview);
            Assert.Equal(new DateTime(2024, 5, 15, 10, 30, 0), story.CreatedAt);
        }
    }
}