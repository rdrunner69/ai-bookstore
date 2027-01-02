namespace StoryTool.Tests;

// #86: on Windows another process can hold the draft for a moment, and the move over it is then refused.
public sealed partial class WriteCommandTests
{
    [Fact]
    public async Task Write_DraftHeldBrieflyDuringSave_RetriesAndExitsZero()
    {
        var release = Task.CompletedTask;
        _writer.BeforeParagraph = draft =>
        {
            if (draft.Paragraphs.Count > 0) return;
            // No FileShare.Delete, so the draft cannot be replaced while this is open.
            var held = new FileStream(Draft(), FileMode.Open, FileAccess.Read, FileShare.Read);
            release = Task.Delay(100).ContinueWith(_ => held.Dispose(), TaskScheduler.Default);
        };

        var code = await Write();
        await release;

        Assert.True(code == 0, Console);
        Assert.Equal(3, ReadDraft(Draft()).Paragraphs.Count);
    }

    // The retry is bounded: a draft that stays held is reported, and the saved draft is not damaged.
    [Fact]
    public async Task Write_DraftStaysHeld_ExitsOneAndKeepsTheDraft()
    {
        FileStream? held = null;
        _writer.BeforeParagraph = _ => held ??= new FileStream(Draft(), FileMode.Open, FileAccess.Read, FileShare.Read);

        int code;
        try
        {
            code = await Write().WaitAsync(TimeSpan.FromSeconds(30));
        }
        finally
        {
            held?.Dispose();
        }

        Assert.Equal(1, code);
        Assert.Contains("--resume", Console);
        Assert.Empty(ReadDraft(Draft()).Paragraphs);
    }
}
