using AIBookstore.Application.Writing;

namespace AIBookstore.Infrastructure.Stories;

// UNAPPROVED PROPOSAL: the genres and beats of docs/story-structure.md section 4, and the interests of
// section 5, still need the owner's approval. Register another IStoryGenreCatalog to replace them.
internal sealed class DefaultStoryGenreCatalog : IStoryGenreCatalog
{
    private static readonly string[] AllAges = ["preschool", "class1-4", "age11-14", "age15-18"];
    private static readonly string[] Younger = ["preschool", "class1-4"];
    private static readonly string[] FromClass1 = ["class1-4", "age11-14", "age15-18"];
    private static readonly string[] Teens = ["age11-14", "age15-18"];

    public IReadOnlyList<GenreDefinition> Genres { get; } =
    [
        new("adventure", AllAges,
            [
                Beat("home", 15, "Home and the hero's wish."),
                Beat("call", 10, "A call or a loss."),
                Beat("journey", 45, "A journey with two or three obstacles."),
                Beat("hardest", 15, "The hardest moment."),
                Beat("return", 15, "Solution and return.")
            ],
            "Adventure with a clear goal and a visible map of places. "
            + "For preschool a garden-sized journey without a villain."),
        new("fantasy", AllAges,
            [
                Beat("world", 15, "The ordinary world and the rule of magic."),
                Beat("problem", 10, "The problem."),
                Beat("trials", 45, "Three trials."),
                Beat("deed", 20, "A clever or kind act."),
                Beat("order", 10, "The new order.")
            ],
            "Fantasy or fairy tale. The magic rules are stated once and never broken."),
        new("mystery", AllAges,
            [
                Beat("puzzle", 15, "The puzzle."),
                Beat("clues", 50, "Clues one to three and one false trail."),
                Beat("insight", 20, "The insight."),
                Beat("explanation", 15, "The explanation.")
            ],
            "Mystery. Every clue used in the solution is shown before it. "
            + "For preschool a question like who made this, with no wrongdoing."),
        new("nature", AllAges,
            [
                Beat("curiosity", 20, "Curiosity."),
                Beat("observe", 50, "Observe and try."),
                Beat("discovery", 20, "Discovery."),
                Beat("close", 10, "A calm close.")
            ],
            "Animals and nature. Facts are correct or clearly pretend."),
        new("friendship", AllAges,
            [
                Beat("situation", 20, "The everyday situation."),
                Beat("friction", 20, "Friction or a newcomer."),
                Beat("misstep", 25, "A misstep."),
                Beat("repair", 25, "Repair."),
                Beat("shared", 10, "A shared moment.")
            ],
            "Friendship and everyday life. Feelings are shown through action."),
        new("humour", AllAges,
            [
                Beat("normal", 15, "Everything is normal."),
                Beat("premise", 15, "One silly premise."),
                Beat("escalation", 50, "Escalation in three steps."),
                Beat("twist", 20, "A twist ending.")
            ],
            "Humour. The joke is never at the expense of a group or a weakness."),
        new("bedtime", Younger,
            [
                Beat("evening", 25, "Evening."),
                Beat("wondering", 40, "A small wondering."),
                Beat("settling", 35, "Settling down with repetition.")
            ],
            "Bedtime story. The energy falls towards the end."),
        new("scifi", FromClass1,
            [
                Beat("world", 15, "The world and one new thing."),
                Beat("use", 20, "The new thing is used."),
                Beat("consequence", 35, "The consequence."),
                Beat("choice", 20, "A choice."),
                Beat("aftermath", 10, "The aftermath.")
            ],
            "Science fiction with consistent technology."),
        new("coming-of-age", Teens,
            [
                Beat("status", 15, "How things stand."),
                Beat("pressure", 20, "Pressure."),
                Beat("strategy", 30, "The wrong strategy."),
                Beat("crisis", 20, "Crisis."),
                Beat("change", 15, "Change.")
            ],
            "Realistic coming of age with an internal change.")
    ];

    public IReadOnlyList<string> Interests { get; } =
        ["animals", "space", "sport", "magic", "mysteries", "machines", "nature", "music", "humour"];

    private static GenreBeat Beat(string id, int share, string guidance) => new(id, share, guidance);
}
