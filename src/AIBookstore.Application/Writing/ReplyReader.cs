using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace AIBookstore.Application.Writing;

// Reads a model reply strictly: a missing or null value makes the whole reply unreadable.
internal static class ReplyReader
{
    // Only these may be absent or null.
    private static readonly string[] Optional = ["ownerId", "placeId", "destroyed", "opens", "closes"];

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    // Separate, because a required property cannot be set on the data that is only written.
    private static readonly JsonSerializerOptions Strict = new(Json)
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { RequireAll } }
    };

    public static T? Read<T>(string reply) where T : class
    {
        try
        {
            using var document = JsonDocument.Parse(reply);
            return HasNull(document.RootElement) ? null : document.RootElement.Deserialize<T>(Strict);
        }
        catch (JsonException)
        {
            // Not passed on: the message can quote model output.
            return null;
        }
    }

    private static void RequireAll(JsonTypeInfo type)
    {
        foreach (var property in type.Properties.Where(p => !Optional.Contains(p.Name)))
        {
            property.IsRequired = true;
        }
    }

    private static bool HasNull(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Null => true,
        JsonValueKind.Array => element.EnumerateArray().Any(HasNull),
        JsonValueKind.Object => element.EnumerateObject()
            .Any(p => HasNull(p.Value) && !(p.Value.ValueKind == JsonValueKind.Null && Optional.Contains(p.Name))),
        _ => false
    };
}
