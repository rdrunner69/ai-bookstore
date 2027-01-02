using AIBookstore.Application.Books;

namespace AIBookstore.Application.Writing;

// Fixed rules only; everything about the story travels in the data. Age rules: story-structure.md section 3.
internal static class StoryPrompts
{
    public static string Skeleton(StoryRequest request) => $$"""
        Plan a children's story. Return the title, premise, theme, characters, places, objects and threads.
        {{AgeRules(request)}}
        Exactly one character has the role "hero" and the name {name}. Write {name} literally and use no other braces.
        Every character's knowsAtStart is empty.
        Each object has either an ownerId (a character id) or a placeId (a place id), never both.
        A thread is an open question of the plot. mayStayOpen is true only for an open ending for ages 15 to 18.
        The interests in the data are optional ideas for the setting or plot.
        {{GenitiveRule(request)}}
        """;

    public static string Beat(StoryRequest request, int budget) => $$"""
        Write the events of one story beat, and any new facts they need, for the outline in the data.
        {{AgeRules(request)}}
        Write {name} literally and use no other braces.
        art describes the picture. Call the hero "{{(request.Language == "de" ? "die Hauptfigur" : "the hero")}}" in art; never write {name} or braces in art.
        Use only the character, place, object and thread ids of the data. Give new events and facts new ids.
        shows lists fact ids only, never object ids.
        Only a character listed in presentIds may learn or use a fact or use an object.
        A character may use a fact only if known lists it for that character in the data. Otherwise put it in learns first,
        in the same event or an earlier one. A clue must be in shows of an earlier event before it is used.
        usedObjectIds lists only objects at this event's place or owned by a character in presentIds.
        changes is empty unless an object moves. In a change set ownerId or placeId and set the other to null;
        both are null only when destroyed is true.
        closes lists only threads that are in openThreads or in opens of this or an earlier event; close each once.
        Unless lastBeat is true, close a thread only when it is answered. If lastBeat is true, close every open thread.
        {{EventRule(request, budget)}}
        """;

    public static string Paragraph(StoryRequest request, int words) => $$"""
        Write the next paragraph of the children's story described in the data.
        {{AgeRules(request)}}
        Write one short paragraph on one line: about {{words}} words, never more than {{BookPlanner.WordLimit(request.AgeGroup, request.Language)}} words.
        Sentences have {{SentenceLength(request.AgeGroup)}} words.
        Tell only what happens in thisEvent; nextEvent comes later. Do not repeat previousParagraphs.
        Add no new named character. Write {name} literally and use no other braces.
        {{NameRule(request)}}
        {{GenitiveRule(request)}}
        """;

    // The child's gender is unknown, and one German text has to serve every wording (design A2).
    private static string NameRule(StoryRequest request) => request.Language == "de"
        ? "Never use a pronoun or a gendered noun for {name}: repeat {name} or restructure the sentence."
        : string.Empty;

    private static string GenitiveRule(StoryRequest request) => request.Language == "de"
        ? "Never add a suffix or apostrophe to {name}: write \"von {name}\" for the genitive."
        : string.Empty;

    // story-structure.md section 3.1: mean and longest sentence.
    private static string SentenceLength(string ageGroup) => ageGroup switch
    {
        "preschool" => "5 to 9 words on average and at most 14",
        "class1-4" => "6 to 10 words on average and at most 16",
        "age11-14" => "9 to 15 words on average and at most 25",
        _ => "11 to 18 words on average and at most 35"
    };

    public const string ParagraphSchema = """
        {"type":"object","required":["paragraph"],"properties":{"paragraph":{"type":"string"}}}
        """;

    // Enough events to hold the budget, and no more than the budget can fill.
    private static string EventRule(StoryRequest request, int budget)
    {
        var (min, max) = ParagraphBand.For(request.AgeGroup, request.Language);
        var longest = 3 * max;
        var fewest = Math.Max(2, (budget + longest - 1) / longest);
        var most = Math.Clamp(budget / min, fewest, Math.Max(6, 2 * fewest));
        return $"Write {fewest} to {most} events. Their words add up to {budget}; each has {min} to {longest} words.";
    }

    private static string AgeRules(StoryRequest request)
    {
        var language = request.Language == "de" ? "German" : "English";
        var rules = request.AgeGroup switch
        {
            "preschool" => """
                Read-aloud story for preschool children. One problem, three similar tries, a safe return.
                One hero, one to three others, one or two places.
                Themes: friendship, family, new things, feelings, bedtime, curiosity.
                Avoid: death, real danger, lasting fear, irony, flashbacks.
                """,
            "class1-4" => """
                Story for ages 6 to 10. A problem, two or three attempts, a setback, the hero solves it.
                Two to five characters, two to four places.
                Themes: school, fairness, courage, animals, discovery, mysteries.
                Avoid: graphic violence, hopeless endings, shaming morals.
                """,
            "age11-14" => """
                Story for ages 11 to 14. Three acts, a midpoint turn, one subplot, the hero's choice decides.
                Three to seven characters.
                Themes: belonging, identity, loyalty, honesty, responsibility, loss handled with support.
                Avoid: explicit sex, gore, glorified self-harm or drugs.
                """,
            _ => """
                Story for ages 15 to 18. Three or four acts; the inner arc matters as much as the plot.
                Three to eight characters.
                Themes: identity, first love, justice, grief, future, moral ambiguity.
                Avoid: explicit sex, method detail for self-harm, suicide or weapons; hate presented approvingly.
                """
        };

        return $"Write every text in {language}.\n{rules}";
    }

    public const string SkeletonSchema = """
        {"type":"object","required":["title","premise","theme","characters","places","objects","threads"],
         "properties":{
          "title":{"type":"string"},"premise":{"type":"string"},"theme":{"type":"string"},
          "characters":{"type":"array","items":{"type":"object",
            "required":["id","name","role","want","fixedTraits","knowsAtStart"],
            "properties":{"id":{"type":"string"},"name":{"type":"string"},"role":{"type":"string"},
              "want":{"type":"string"},"fixedTraits":{"type":"array","items":{"type":"string"}},
              "knowsAtStart":{"type":"array","items":{"type":"string"},"maxItems":0}}}},
          "places":{"type":"array","items":{"type":"object","required":["id","name","fixedFeatures"],
            "properties":{"id":{"type":"string"},"name":{"type":"string"},
              "fixedFeatures":{"type":"array","items":{"type":"string"}}}}},
          "objects":{"type":"array","items":{"type":"object","required":["id","name","ownerId","placeId"],
            "properties":{"id":{"type":"string"},"name":{"type":"string"},
              "ownerId":{"type":["string","null"]},"placeId":{"type":["string","null"]}}}},
          "threads":{"type":"array","items":{"type":"object","required":["id","question","mayStayOpen"],
            "properties":{"id":{"type":"string"},"question":{"type":"string"},"mayStayOpen":{"type":"boolean"}}}}}}
        """;

    public const string BeatSchema = """
        {"type":"object","required":["events","facts"],
         "properties":{
          "events":{"type":"array","items":{"type":"object",
            "required":["id","beatId","summary","placeId","presentIds","words","art","learns","uses","shows",
              "usedObjectIds","changes","opens","closes"],
            "properties":{"id":{"type":"string"},"beatId":{"type":"string"},"summary":{"type":"string"},
              "placeId":{"type":"string"},"presentIds":{"type":"array","items":{"type":"string"}},
              "words":{"type":"integer"},"art":{"type":"string"},
              "learns":{"type":"array","items":{"type":"object","required":["characterId","factId"],
                "properties":{"characterId":{"type":"string"},"factId":{"type":"string"}}}},
              "uses":{"type":"array","items":{"type":"object","required":["characterId","factId"],
                "properties":{"characterId":{"type":"string"},"factId":{"type":"string"}}}},
              "shows":{"type":"array","items":{"type":"string"}},
              "usedObjectIds":{"type":"array","items":{"type":"string"}},
              "changes":{"type":"array","items":{"type":"object",
                "required":["objectId","ownerId","placeId","destroyed"],
                "properties":{"objectId":{"type":"string"},"ownerId":{"type":["string","null"]},
                  "placeId":{"type":["string","null"]},"destroyed":{"type":"boolean"}}}},
              "opens":{"type":"array","items":{"type":"string"}},
              "closes":{"type":"array","items":{"type":"string"}}}}},
          "facts":{"type":"array","items":{"type":"object","required":["id","text","isTrue","isClue"],
            "properties":{"id":{"type":"string"},"text":{"type":"string"},
              "isTrue":{"type":"boolean"},"isClue":{"type":"boolean"}}}}}}
        """;
}
