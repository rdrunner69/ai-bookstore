namespace AIBookstore.Application.Tests;

// #65 slice 3b, design tests 10-19: the hard rules of design section 8.1.
public class OutlineValidatorTests
{
    // Exactly these faults, so a validator that reports too much fails as well.
    private static void AssertFaults(Sample sample, params (string Code, string? EventId)[] expected) =>
        Assert.Equal(expected, sample.Faults());

    // T10
    [Fact]
    public void Validate_ConsistentOutline_HasNoFaults()
    {
        AssertFaults(new Sample());
    }

    // T11
    [Fact]
    public void Validate_DuplicateIdOrUnknownReference_Faults()
    {
        var duplicate = new Sample();
        duplicate.Edit("e4", e => e with { Id = "e3" });
        AssertFaults(duplicate, ("duplicate_id", "e3"));

        var duplicateFact = new Sample();
        duplicateFact.Facts.Add(new("f1", IsClue: true));
        AssertFaults(duplicateFact, ("duplicate_id", null));

        var place = new Sample();
        place.Edit("e4", e => e with { PlaceId = "p9" });
        AssertFaults(place, ("unknown_reference", "e4"));

        var character = new Sample();
        character.Edit("e4", e => e with { Present = ["hero", "ghost"] });
        AssertFaults(character, ("unknown_reference", "e4"));

        var fact = new Sample();
        fact.Edit("e4", e => e with { Shows = ["f9"] });
        AssertFaults(fact, ("unknown_reference", "e4"));
    }

    // T11 (PR #70 review): a null or missing placeId must be a fault, not a crash while writing.
    [Fact]
    public void Validate_EventWithoutPlaceId_FaultsThatEvent()
    {
        var sample = new Sample();
        sample.Edit("e4", e => e with { PlaceId = null! });

        Assert.Contains(sample.Faults(), f => f.EventId == "e4");
    }

    // T18 (PR #70 review): German cannot take a suffix or apostrophe on {name}, in the title either.
    [Theory]
    [InlineData("{name}s Laterne")]
    [InlineData("{name}'s Laterne")]
    public void Validate_GermanTitleMisusesName_Faults(string title)
    {
        var sample = new Sample { Language = "de", Title = title };

        Assert.Contains(sample.Faults(), f => f.EventId is null);
    }

    // T18: the English genitive and a plain German name token stay valid.
    [Theory]
    [InlineData("en", "{name}'s Lantern")]
    [InlineData("de", "{name} und die Laterne")]
    public void Validate_TitleUsesNameCorrectly_HasNoFaults(string language, string title)
    {
        AssertFaults(new Sample { Language = language, Title = title });
    }

    // T11: exactly one hero.
    [Theory]
    [InlineData("friend", "friend")]
    [InlineData("hero", "hero")]
    public void Validate_NotExactlyOneHero_Faults(string first, string second)
    {
        var sample = new Sample();
        sample.People[0] = sample.People[0] with { Role = first };
        sample.People[1] = sample.People[1] with { Role = second };

        AssertFaults(sample, ("hero_count", null));
    }

    // T11: required text is not empty.
    [Fact]
    public void Validate_EmptyRequiredText_Faults()
    {
        var title = new Sample { Title = " " };
        AssertFaults(title, ("empty_text", null));

        var summary = new Sample();
        summary.Edit("e2", e => e with { Summary = "" });
        AssertFaults(summary, ("empty_text", "e2"));
    }

    // T12
    [Fact]
    public void Validate_LearnerNotPresent_Faults()
    {
        var learner = new Sample();
        learner.Facts.Add(new("f2"));
        learner.Edit("e3", e => e with { Learns = [("friend", "f2")] });
        AssertFaults(learner, ("not_present", "e3"));

        var user = new Sample();
        user.People[1] = user.People[1] with { KnowsAtStart = ["f1"] };
        user.Edit("e3", e => e with { Uses = [("friend", "f1")] });
        AssertFaults(user, ("not_present", "e3"));
    }

    // T13
    [Fact]
    public void Validate_FactUsedBeforeLearned_Faults()
    {
        var sample = new Sample();
        sample.Edit("e2", e => e with { Uses = [("friend", "f1")] });
        sample.Edit("e4", e => e with { Learns = [("friend", "f1")] });

        AssertFaults(sample, ("fact_unknown", "e2"));

        // Learned in the same event, or known at the start, is enough.
        var same = new Sample();
        same.Edit("e2", e => e with { Learns = [("friend", "f1")], Uses = [("friend", "f1")] });
        AssertFaults(same);

        var start = new Sample();
        start.People[1] = start.People[1] with { KnowsAtStart = ["f1"] };
        start.Edit("e2", e => e with { Uses = [("friend", "f1")] });
        AssertFaults(start);
    }

    // T14
    [Fact]
    public void Validate_ObjectElsewhereOrDestroyed_Faults()
    {
        var elsewhere = new Sample();
        elsewhere.Things.Add(new("lamp", null, "p2"));
        elsewhere.Edit("e1", e => e with { Objects = ["lamp"] });
        AssertFaults(elsewhere, ("object_unavailable", "e1"));

        var ownerAbsent = new Sample();
        ownerAbsent.Things.Add(new("lamp", "friend", null));
        ownerAbsent.Edit("e3", e => e with { Objects = ["lamp"] });
        AssertFaults(ownerAbsent, ("object_unavailable", "e3"));

        var destroyed = new Sample();
        destroyed.Edit("e2", e => e with { Changes = [new("key", "hero", null, Destroyed: true)] });
        AssertFaults(destroyed, ("object_unavailable", "e3"));
    }

    // T15
    [Fact]
    public void Validate_ThreadClosedBeforeOpenedOrTwice_Faults()
    {
        var early = new Sample();
        early.Threads.Add(new("t2"));
        early.Edit("e1", e => e with { Closes = ["t2"] });
        AssertFaults(early, ("thread_order", "e1"));

        var twice = new Sample();
        twice.Edit("e2", e => e with { Closes = ["t1"] });
        AssertFaults(twice, ("thread_order", "e4"));
    }

    // T16
    [Theory]
    [InlineData("class1-4", false, true)]
    [InlineData("class1-4", true, true)]
    [InlineData("age15-18", false, true)]
    [InlineData("age15-18", true, false)]
    public void Validate_ThreadLeftOpen_FaultsUnlessAllowedForOldestGroup(
        string ageGroup, bool mayStayOpen, bool faults)
    {
        var sample = new Sample { AgeGroup = ageGroup };
        sample.Threads[0] = new("t1", mayStayOpen);
        sample.Edit("e4", e => e with { Closes = [] });

        AssertFaults(sample, faults ? [("thread_open", null)] : []);
    }

    // T16: only one thread may stay open.
    [Fact]
    public void Validate_TwoThreadsLeftOpenForOldestGroup_Faults()
    {
        var sample = new Sample { AgeGroup = "age15-18" };
        sample.Threads = [new("t1", true), new("t2", true)];
        sample.Edit("e1", e => e with { Opens = ["t1", "t2"] });
        sample.Edit("e4", e => e with { Closes = [] });

        AssertFaults(sample, ("thread_open", null));
    }

    // T17
    [Fact]
    public void Validate_ClueUsedButNeverShown_Faults()
    {
        static Sample With(bool isClue)
        {
            var sample = new Sample();
            sample.Facts.Add(new("f2", isClue));
            sample.People[1] = sample.People[1] with { KnowsAtStart = ["f2"] };
            sample.Edit("e2", e => e with { Uses = [("friend", "f2")] });
            return sample;
        }

        AssertFaults(With(isClue: true), ("clue_not_shown", "e2"));
        AssertFaults(With(isClue: false));

        var shown = With(isClue: true);
        shown.Edit("e1", e => e with { Shows = ["f1", "f2"] });
        AssertFaults(shown);
    }

    // T18
    [Fact]
    public void Validate_BraceOtherThanName_Faults()
    {
        var title = new Sample { Title = "The {boy|girl|child} Lantern" };
        AssertFaults(title, ("braces", null));

        var summary = new Sample();
        summary.Edit("e2", e => e with { Summary = "{hero} runs." });
        AssertFaults(summary, ("braces", "e2"));

        var stray = new Sample();
        stray.Edit("e2", e => e with { Summary = "A stray } brace." });
        AssertFaults(stray, ("braces", "e2"));

        // No braces at all in art, not even the name.
        var art = new Sample();
        art.Edit("e3", e => e with { Art = "{name} in a garden" });
        AssertFaults(art, ("braces", "e3"));

        var name = new Sample { Title = "{name} and the Lantern" };
        name.Edit("e2", e => e with { Summary = "{name} runs." });
        AssertFaults(name);
    }

    // T19: shortest paragraph <= Words <= 3 x longest paragraph of the age group and language.
    [Theory]
    [InlineData("en", 19, true)]
    [InlineData("en", 20, false)]
    [InlineData("en", 180, false)]
    [InlineData("en", 181, true)]
    [InlineData("de", 150, false)]
    [InlineData("de", 151, true)]
    public void Validate_EventWordsOutOfRange_Faults(string language, int words, bool faults)
    {
        // The beat budgets follow the event, so only the event limit is tested.
        var sample = new Sample { Language = language, Shares = [words + 100, 200], TargetWords = words + 300 };
        sample.Edit("e1", e => e with { Words = words });

        AssertFaults(sample, faults ? [("words_out_of_range", "e1")] : []);
    }

    // T19: a beat's word sum stays within 10 % of its share of the target.
    [Theory]
    [InlineData(80, false)]
    [InlineData(120, false)]
    [InlineData(79, true)]
    [InlineData(121, true)]
    public void Validate_BeatWordsOffBudget_Faults(int words, bool faults)
    {
        var sample = new Sample();
        sample.Edit("e1", e => e with { Words = words });

        AssertFaults(sample, faults ? [("beat_words", null)] : []);
    }
}
