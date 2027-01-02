namespace StoryTool.Tests;

// #86: on Windows another process can hold the draft for a moment, and the move over it is then refused.
// The move is replaced here, so that the refusal is the same on every system.
public sealed partial class WriteCommandTests
{
    private Action<string, string>? _move;

    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    public async Task Write_MoveFailsAFewTimes_RetriesAndExitsZero(Type refusal)
    {
        var refused = 0;
        _move = (source, destination) =>
        {
            if (refused < 3)
            {
                refused++;
                throw (Exception)Activator.CreateInstance(refusal, "Refused.")!;
            }

            File.Move(source, destination, overwrite: true);
        };

        var code = await Write();

        Assert.True(code == 0, Console);
        Assert.Equal(3, refused);
        Assert.Equal(3, ReadDraft(Draft()).Paragraphs.Count);
    }

    // The first save, of the outline, goes through; every attempt of the next one is refused.
    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    public async Task Write_MoveKeepsFailing_TriesSixTimesAndKeepsTheSavedDraft(Type refusal)
    {
        var saved = "";
        var attempts = 0;
        _move = (source, destination) =>
        {
            if (!File.Exists(destination))
            {
                File.Move(source, destination);
                saved = File.ReadAllText(destination);
                return;
            }

            attempts++;
            throw (Exception)Activator.CreateInstance(refusal, "Refused.")!;
        };

        var code = await Write().WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(1, code);
        Assert.Equal(6, attempts);
        Assert.Equal(saved, File.ReadAllText(Draft()));
        Assert.Contains("--resume", Console);
    }

    // The temporary file holds the paragraph that was paid for.
    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    public async Task Write_MoveKeepsFailing_KeepsTheTemporaryFileAndNamesIt(Type refusal)
    {
        _move = (source, destination) =>
        {
            if (File.Exists(destination)) throw (Exception)Activator.CreateInstance(refusal, "Refused.")!;
            File.Move(source, destination);
        };

        var code = await Write().WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(1, code);
        Assert.Single(ReadDraft(Draft() + ".tmp").Paragraphs);
        Assert.Contains(Draft() + ".tmp", _err.ToString());
    }
}
