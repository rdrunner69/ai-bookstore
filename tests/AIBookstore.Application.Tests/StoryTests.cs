using System;
using Xunit;

namespace AIBookstore.Application.Tests
{
    public class StoryTests
    {
        [Fact]
        public void NewStory_Defaults_AreEmptyStringsAndZero()
        {
            // Arrange
            var story = new Story();

            // Act & Assert
            Assert.NotNull(story);
            Assert.Equal(0, story.Id);
            Assert.Equal(string.Empty, story.Folder);
            Assert.Equal(string.Empty, story.AgeGroup);
            Assert.Equal(string.Empty, story.Title);
            Assert.Equal(string.Empty, story.Tags);
            Assert.Equal(0, story.WordCount);
            Assert.Equal(string.Empty, story.FilePath);
            Assert.Equal(string.Empty, story.BodyPreview);
            Assert.Equal(default(DateTime), story.CreatedAt);
        }
    }
}