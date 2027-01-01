using System.Collections;
using System.Reflection;
using System.Runtime.ExceptionServices;
using AIBookstore.Application.Books;
using AIBookstore.Application.Stories;

namespace AIBookstore.Application.Tests;

/// <summary>
/// #68 book-preview design section 2. The page model does not exist yet, so it is reached by
/// reflection: a missing type or member fails an assertion that names the seam.
/// </summary>
internal static class BookSeam
{
    private const string Namespace = "AIBookstore.Application.Books.";

    public static Type Type(string name)
    {
        var type = typeof(BookPlanner).Assembly.GetType(Namespace + name);
        Assert.True(type is not null, $"Missing seam: {Namespace}{name}");
        return type!;
    }

    public static object? Get(object target, string property)
    {
        var info = target.GetType().GetProperty(property);
        Assert.True(info is not null, $"Missing seam: {target.GetType().Name}.{property}");
        return info!.GetValue(target);
    }

    public static object New(string typeName, params object?[] arguments)
    {
        var type = Type(typeName);
        var constructor = type.GetConstructors().SingleOrDefault(c => c.GetParameters().Length == arguments.Length);
        Assert.True(constructor is not null,
            $"Missing seam: {typeName} constructor with {arguments.Length} parameters");
        return constructor!.Invoke(arguments);
    }

    public static object? CallStatic(string typeName, string method, params object?[] arguments) =>
        Call(Type(typeName), null, method, arguments);

    public static object? Call(Type type, object? target, string method, params object?[] arguments)
    {
        var info = type.GetMethods().SingleOrDefault(m => m.Name == method && m.GetParameters().Length == arguments.Length);
        Assert.True(info is not null, $"Missing seam: {type.Name}.{method} with {arguments.Length} parameters");
        try
        {
            return info!.Invoke(target, arguments);
        }
        catch (TargetInvocationException e) when (e.InnerException is not null)
        {
            ExceptionDispatchInfo.Throw(e.InnerException);
            throw;
        }
    }

    /// <summary>BookDocumentBuilder.Build(new BookSource(...)).</summary>
    public static object Build(
        ParsedStory story,
        string storyId = "preschool/test-story",
        bool isDraft = false,
        (ChildName, ChildWording)? child = null,
        StoryTranslation translation = StoryTranslation.Original)
    {
        var builderType = Type("BookDocumentBuilder");
        Assert.True(Type("IBookDocumentBuilder").IsAssignableFrom(builderType),
            "BookDocumentBuilder must implement IBookDocumentBuilder");
        var source = New("BookSource", story, storyId, isDraft, child, "love", translation);
        var result = Call(builderType, Activator.CreateInstance(builderType), "Build", source);
        Assert.NotNull(result);
        return result!;
    }

    /// <summary>The document of a result that must have succeeded.</summary>
    public static object Document(object result)
    {
        Assert.Null(Get(result, "Failure"));
        var document = Get(result, "Document");
        Assert.NotNull(document);
        return document!;
    }

    public static List<Sheet> Sheets(object document) =>
        ((IEnumerable)Get(document, "Pages")!).Cast<object>()
            .Select(page => new Sheet(
                (int)Get(page, "Number")!,
                (BookPageKind)Get(page, "Kind")!,
                ((IEnumerable<string>)Get(page, "Paragraphs")!).ToList(),
                Get(page, "Image")))
            .ToList();

    /// <summary>Every string reachable through the public properties of the model.</summary>
    public static List<string> Strings(object root)
    {
        var found = new List<string>();
        Walk(root);
        return found;

        void Walk(object? value)
        {
            switch (value)
            {
                case null:
                    return;
                case string text:
                    found.Add(text);
                    return;
                case IEnumerable items:
                    foreach (var item in items)
                    {
                        Walk(item);
                    }

                    return;
            }

            if (value.GetType().Namespace?.StartsWith("AIBookstore", StringComparison.Ordinal) != true
                || value.GetType().IsEnum)
            {
                return;
            }

            foreach (var property in value.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
                         .Where(p => p.GetIndexParameters().Length == 0))
            {
                Walk(property.GetValue(value));
            }
        }
    }

    public sealed record Sheet(int Number, BookPageKind Kind, IReadOnlyList<string> Paragraphs, object? Image);
}
