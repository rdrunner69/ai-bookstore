using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using AIBookstore.Application.Stories;
using AIBookstore.Application.Writing;

namespace AIBookstore.Application.Tests;

// #65 slice 3c: StoryWriter and its new types do not exist yet, so they are reached by name.
// A missing one fails an assertion instead of breaking the build.
internal sealed record AiCall(string Instruction, string Data, string Schema, double Temperature)
{
    public string Text => Instruction + "\n" + Data;
}

// Records every call and returns the scripted replies in order.
internal sealed class ScriptedAi : IAiClient
{
    public List<AiCall> Calls { get; } = [];
    public Queue<Func<string>> Replies { get; } = new();

    public void Reply(params string[] replies)
    {
        foreach (var reply in replies) Replies.Enqueue(() => reply);
    }

    public Task<string> CompleteJsonAsync(
        string instruction, string data, string schema, CancellationToken ct = default)
        => Run(instruction, data, schema, 0, ct);

    public Task<string> CompleteJsonAtAsync(
        string instruction, string data, string schema, double temperature, CancellationToken ct = default)
        => Run(instruction, data, schema, temperature, ct);

    private Task<string> Run(string instruction, string data, string schema, double temperature, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Calls.Add(new AiCall(instruction, data, schema, temperature));
        Assert.True(Replies.Count > 0, $"Unexpected model call number {Calls.Count}");
        return Task.FromResult(Replies.Dequeue()());
    }
}

// Implements any interface found at run time.
public class SeamProxy : DispatchProxy
{
    public Func<MethodInfo, object?[]?, object?> Handler { get; set; } = (_, _) => null;

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => Handler(targetMethod!, args);

    public static object For(Type contract, Func<MethodInfo, object?[]?, object?> handler)
    {
        var create = typeof(DispatchProxy).GetMethods()
            .Single(m => m.Name == nameof(Create) && m.GetGenericArguments().Length == 2)
            .MakeGenericMethod(contract, typeof(SeamProxy));
        var proxy = create.Invoke(null, null)!;
        ((SeamProxy)proxy).Handler = handler;
        return proxy;
    }
}

internal static class Writer
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // The writer takes the AI client, the genre catalog and options. Other interfaces get a silent stand-in.
    public static object Create(ScriptedAi ai, params GenreDefinition[] genres)
    {
        var type = WritingSeam.Type("StoryWriter");
        var catalogType = WritingSeam.Type("IStoryGenreCatalog");
        var catalog = SeamProxy.For(catalogType, (method, _) => method.Name switch
        {
            "get_Genres" => (IReadOnlyList<GenreDefinition>)genres,
            "get_Interests" => (IReadOnlyList<string>)new[] { "animals", "space", "music", "sport" },
            _ => null
        });

        var constructor = type.GetConstructors().OrderByDescending(c => c.GetParameters().Length).FirstOrDefault();
        Assert.True(constructor is not null, "Missing seam: public StoryWriter constructor");
        var args = constructor!.GetParameters().Select(p =>
        {
            if (p.ParameterType == typeof(IAiClient)) return ai;
            if (p.ParameterType == catalogType) return catalog;
            if (p.ParameterType.IsInterface) return SeamProxy.For(p.ParameterType, (_, _) => null);
            if (p.HasDefaultValue) return p.DefaultValue;
            return Activator.CreateInstance(p.ParameterType);
        }).ToArray();
        return constructor.Invoke(args);
    }

    public static Task<object> Outline(object writer, StoryRequest request, CancellationToken ct = default)
        => Call(writer, "CreateOutlineAsync", request, ct);

    // Slice 3d: not there yet, so it is reached by name too.
    public static async Task<StoryDraft> WriteNext(object writer, StoryDraft draft, CancellationToken ct = default)
        => (StoryDraft)await Call(writer, "WriteNextParagraphAsync", draft, ct);

    // Slice 3f: the review method and its finding type are reached by name.
    public static Task<object> Review(object writer, StoryDraft draft, CancellationToken ct = default)
        => Call(writer, "ReviewAsync", draft, ct);

    private static async Task<object> Call(object writer, string name, object argument, CancellationToken ct)
    {
        var method = writer.GetType().GetMethod(name, [argument.GetType(), typeof(CancellationToken)]);
        Assert.True(method is not null, $"Missing seam: StoryWriter.{name}({argument.GetType().Name}, CancellationToken)");
        Task task;
        try
        {
            task = (Task)method!.Invoke(writer, [argument, ct])!;
        }
        catch (TargetInvocationException e)
        {
            ExceptionDispatchInfo.Capture(e.InnerException!).Throw();
            throw;
        }

        await task;
        return task.GetType().GetProperty("Result")!.GetValue(task)!;
    }

    public static StoryOutline OutlineOf(object draft) => (StoryOutline)WritingSeam.Get(draft, "Outline")!;

    // Slice 3e: Finish method exposed by reflection.
    public static async Task<object> Finish(object writer, StoryDraft draft, CancellationToken ct = default)
        => (object)await Call(writer, "Finish", draft, ct);

    // Exactly StoryWritingException; returns it so the caller can check what it carries.
    public static async Task<Exception> Fails(Func<Task> act)
    {
        var expected = WritingSeam.Type("StoryWritingException");
        var thrown = await Record.ExceptionAsync(act);
        Assert.NotNull(thrown);
        Assert.Equal(expected, thrown!.GetType());
        return thrown;
    }
}
