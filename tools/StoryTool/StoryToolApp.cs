using AIBookstore.Application.Stories;

namespace StoryTool;

public static class StoryToolApp
{
    public static Task<int> RunAsync(
        string[] args,
        TextWriter output,
        TextWriter error,
        Func<IStoryCatalog?> catalog,
        Func<string, string, Task<int>> propose) =>
        throw new NotImplementedException();
}
