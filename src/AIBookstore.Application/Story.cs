using System;

namespace AIBookstore.Application
{
    public class Story
    {
        public int Id { get; set; }
        public string Folder { get; set; } = string.Empty;
        public string AgeGroup { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Tags { get; set; } = string.Empty;
        public int WordCount { get; set; }
        public string FilePath { get; set; } = string.Empty;
        public string BodyPreview { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
    }
}