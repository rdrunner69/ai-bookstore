namespace AIBookstore.Application.Tests;

// #65 slice 3b, design tests 6-9: state is replayed from the outline.
public class KnowledgeStateTests
{
    // T6
    [Fact]
    public void Before_FactLearnedEarlier_IsKnownOnlyToThatCharacter()
    {
        var sample = new Sample();
        sample.Facts.Add(new("f2"));
        sample.People[1] = sample.People[1] with { KnowsAtStart = ["f2"] };

        var state = sample.Before(1);

        Assert.Equal(["f1"], state.Known("hero"));
        Assert.Equal(["f2"], state.Known("friend"));
        // The reader has seen f1; f2 was only known at the start, never shown or learned.
        Assert.Equal(["f1"], state.ReaderFacts);
    }

    // T7
    [Fact]
    public void Before_FactLearnedInLaterEvent_IsUnknown()
    {
        var sample = new Sample();
        sample.Facts.Add(new("f2"));
        sample.Edit("e3", e => e with { Learns = [("hero", "f2")] });

        var atE3 = sample.Before(2);
        var atE4 = sample.Before(3);

        Assert.Equal(["f1"], atE3.Known("hero"));
        Assert.Equal(["f1"], atE3.ReaderFacts);
        Assert.Equal(["f1", "f2"], atE4.Known("hero"));
        Assert.Equal(["f1", "f2"], atE4.ReaderFacts);
        Assert.Empty(sample.Before(0).Known("hero"));
        Assert.Empty(sample.Before(0).ReaderFacts);
    }

    // T8
    [Fact]
    public void Before_ObjectHandedOver_HasNewOwner()
    {
        var sample = new Sample();
        sample.Edit("e3", e => e with { Changes = [new("key", null, null, Destroyed: true)] });

        Assert.Equal((null, "p1", false), sample.Before(1).Object("key"));
        Assert.Equal(("hero", null, false), sample.Before(2).Object("key"));
        Assert.True(sample.Before(3).Object("key").Destroyed);
    }

    // T9
    [Fact]
    public void Before_ThreadOpenedNotClosed_IsOpen()
    {
        var sample = new Sample();

        Assert.Empty(sample.Before(0).OpenThreads);
        Assert.Equal(["t1"], sample.Before(1).OpenThreads);
        Assert.Equal(["t1"], sample.Before(3).OpenThreads);
        Assert.Empty(sample.Before(4).OpenThreads);
    }
}
