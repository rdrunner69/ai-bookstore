using System.Diagnostics.CodeAnalysis;

namespace AIBookstore.Application.Stories;

// Personal data: a class, not a string, so it cannot be printed or serialised by accident.
public sealed class ChildName
{
    private ChildName()
    {
    }

    // Stub (#35): rejects everything.
    public static bool TryCreate(string? input, [NotNullWhen(true)] out ChildName? name)
    {
        name = null;
        return false;
    }

    // Stub (#35).
    public string Reveal() => string.Empty;

    public override string ToString() => "***";
}
