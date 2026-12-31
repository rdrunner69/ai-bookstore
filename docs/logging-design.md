# Logging design (M1.1)

Card d3840f69, branch `feat/issue-5-m1` (PR #9). Implement exactly as written.

**Framework:** Serilog underneath. **Logging is a service:** Application and Web code depend on `ILogService<T>` (section 2), not on `ILogger<T>`. Only `Infrastructure/Logging` uses `ILogger` directly. No `Serilog.Log.*` anywhere. Serilog types appear only in `Infrastructure/Logging` and `Program.cs`.

**Fail-safe:** a logging failure never reaches the caller and never stops the app (section 7).

## 1. Modes

One setting: `Logging:Mode` (env var `Logging__Mode`). Read at startup; changing it needs a restart.

| Mode (most to least detail) | Serilog minimum | ILogger level | Outbound calls |
|---|---|---|---|
| `Debug` | Verbose | Trace and up | summary + redacted SQL text + successful connection opens |
| `Verbose` | Debug | Debug and up | summary |
| `Normal` (default) | Information | Information and up | summary |
| `Low` | Warning | Warning and up | summary (kept by an override) |

The names differ from Serilog's: our `Debug` is Serilog `Verbose`.

Parsing: trim, ignore case, accept only these four names (reject numbers such as `"0"`). Missing or blank means `Normal`, silently. Any other value means `Normal` plus one Warning at startup: `Unknown Logging:Mode '{Value}', using Normal`. Never fail startup.

File settings: the file sink is on only if `Logging:File:Enabled` parses as `true`. If `Logging:File` is missing, logging is console only. If any value in it is invalid (non-boolean `Enabled`, blank or unusable `Path`, `RetainedFileCount` not a positive integer), use console only and report it (section 7).

Fixed overrides, the same in all modes:

| SourceContext | Level | Reason |
|---|---|---|
| `AIBookstore.Outbound` | Verbose | outbound events survive `Low` |
| `Microsoft.EntityFrameworkCore.Database.Command` | Fatal | interceptor replaces it (no double log) |
| `Microsoft.EntityFrameworkCore.Query` / `.Update` | Fatal | these log full DB exceptions; callers still receive the exception |
| `System.Net.Http` | Fatal | .NET 8 logs full URLs including query strings |
| `Microsoft.AspNetCore` | Warning | request-start logs include query strings |

Remove the `Logging:LogLevel` sections from both appsettings files; Serilog replaces the logger factory, so they would be ignored.

## 2. Files and contracts

**Application**: one file, `src/AIBookstore.Application/Logging/ILogService.cs`. No package references.

```csharp
namespace AIBookstore.Application.Logging;

public interface ILogService<T>
{
    void Trace(string messageTemplate, params object?[] args);
    void Debug(string messageTemplate, params object?[] args);
    void Info(string messageTemplate, params object?[] args);
    void Warning(string messageTemplate, params object?[] args);
    void Error(Exception? exception, string messageTemplate, params object?[] args);
}
```

No method may throw. `Info` maps to `Information`; the others keep their names.

**Infrastructure**: everything else, in `src/AIBookstore.Infrastructure/Logging/`, namespace `AIBookstore.Infrastructure.Logging`.

```csharp
public enum LogMode { Debug, Verbose, Normal, Low }

public enum OutboundOutcome { Success, Failure, Cancelled }

public sealed record OutboundCall(
    string Kind,        // "db", "http", "sdk"
    string Target,
    string Operation,
    TimeSpan Duration,
    OutboundOutcome Outcome,
    int? StatusCode = null,      // HTTP status or SqlException.Number
    string? ErrorType = null);   // exception type name, never the message

public interface IOutboundCallLogger
{
    void Log(OutboundCall call);

    Task<T> TrackAsync<T>(string target, string operation,
        Func<CancellationToken, Task<T>> action, CancellationToken ct = default);

    Task TrackAsync(string target, string operation,
        Func<CancellationToken, Task> action, CancellationToken ct = default);
}
```

| File | Content |
|---|---|
| `LogMode.cs`, `OutboundCall.cs`, `IOutboundCallLogger.cs` | above |
| `LogService.cs` | `LogService<T> : ILogService<T>` over `ILogger<T>`; each method body in try/catch |
| `LoggingFailSafe.cs`, `DropMonitor.cs` | section 7 |
| `OutboundCallLogger.cs` | category `AIBookstore.Outbound`; `TrackAsync` uses Kind `sdk`, rethrows unchanged |
| `OutboundDbInterceptor.cs` | section 3 |
| `OutboundHttpLoggingHandler.cs` | `DelegatingHandler`, section 4 |
| `OutboundLoggingFilter.cs` | `IHttpMessageHandlerBuilderFilter`, section 4 |
| `RedactionEnricher.cs`, `SanitizingSink.cs` | section 6 |
| `LogModeReporter.cs` | `IHostedService`; logs `Logging mode {Mode}` (Information) and the unknown-value Warning |
| `LoggingSetup.cs` | below |

```csharp
public static class LoggingSetup
{
    public static LogMode ParseMode(string? value, out bool recognised);   // blank => Normal, true

    // minimum level, overrides, FromLogContext, RedactionEnricher, WriteTo SanitizingSink(output)
    public static LoggerConfiguration Configure(LoggerConfiguration cfg, LogMode mode, ILogEventSink output);

    public static ILogEventSink CreateOutputSink(IConfiguration config);   // console + file

    public static IServiceCollection AddAppLogging(this IServiceCollection services,
        IConfiguration config, ILogEventSink? output = null);

    public static IServiceCollection AddOutboundLogging(this IServiceCollection services);
}
```

**Event shape** (one event per call, constant template):

`Outbound {Kind} {Target} {Operation} {Outcome} in {DurationMs} ms (status {StatusCode}, error {ErrorType})`

`DurationMs` is a `double`. Level: Success = Information, Cancelled = Warning, Failure with a status code from HTTP = Warning, any failure caused by an exception or a DB error = Error.

## 3. Database calls

`OutboundDbInterceptor : IDbCommandInterceptor, IDbConnectionInterceptor, IDbTransactionInterceptor`. Implement both sync and async forms; return the incoming result unchanged.

| Callback | Logged as |
|---|---|
| `ReaderExecuted`, `NonQueryExecuted`, `ScalarExecuted` | Success |
| `CommandFailed` | Failure, `ErrorType` (+ `SqlException.Number` as `StatusCode`) |
| `CommandCanceled` | Cancelled |
| `ConnectionFailed` | Failure, Operation `CONNECT` |
| `TransactionCommitted` / `TransactionRolledBack` | Success, Operation `COMMIT` / `ROLLBACK` |
| `TransactionFailed` | Failure, Operation `TRANSACTION` |
| `ConnectionOpened` | MEL Trace only (seen in `Debug`) |

- Target: `{connection.DataSource}/{connection.Database}`. Never `ConnectionString`.
- Operation: first match of `\b(SELECT|INSERT|UPDATE|DELETE|MERGE)\b` (ignore case), upper-cased; otherwise `SQL`. Append ` ({eventData.CommandSource})`.
- Duration: `eventData.Duration`. For readers this is time to the first result, not the time to read all rows. An error while reading rows is not logged here; this is a known limit.
- `Debug` mode: an extra Trace event `SQL {CommandText}` with string literals replaced first: `Regex.Replace(sql, "'(?:[^']|'')*'", "'?'")`. Never read `command.Parameters`. Never call `EnableSensitiveDataLogging`.
- Repositories must not log their own database calls.

## 4. HTTP and other outbound calls

**HttpClient (Ollama, Stripe, SendGrid, Blob).** `AddOutboundLogging` does:

```csharp
services.AddLogging();
services.TryAddSingleton(typeof(ILogService<>), typeof(LogService<>));
services.TryAddSingleton<IOutboundCallLogger, OutboundCallLogger>();
services.ConfigureHttpClientDefaults(b => b.RemoveAllLoggers());
services.TryAddEnumerable(ServiceDescriptor.Singleton<IHttpMessageHandlerBuilderFilter, OutboundLoggingFilter>());
services.TryAddSingleton<OutboundDbInterceptor>();
```

The filter calls `next(builder)` and then `builder.AdditionalHandlers.Add(new OutboundHttpLoggingHandler(logger))`. This makes the handler innermost, so each retry attempt is logged once.

- Target: `{scheme}://{host}:{port}` built from `Uri.Scheme/Host/Port` (this drops user info).
- Operation: `{METHOD} {uri.AbsolutePath}` (no query, no fragment).
- Status < 400 is Success; 400 and above is Failure. Exceptions are Failure and rethrown. If the caller's token is cancelled, Cancelled; a timeout is Failure.
- Never log headers or bodies, in any mode.
- Duration ends when response headers arrive. Automatic redirects count as one call.

**SDKs.** An SDK is covered only if it is given a factory client. It must then not also be wrapped in `TrackAsync`.

| SDK (later milestones) | How |
|---|---|
| Ollama | typed client via `AddHttpClient<IAiClient, ...>` |
| Azure Blob, Key Vault | `options.Transport = new HttpClientTransport(factory.CreateClient("blob"))`. By default the Azure SDK bypasses the factory. |
| Stripe.net | `new StripeClient(key, httpClient: new SystemNetHttpClient(factory.CreateClient("stripe")))` |
| SendGrid | `new SendGridClient(factory.CreateClient("sendgrid"), key)` |
| No HttpClient hook (raw ADO.NET, SMTP, etc.) | wrap every call in `IOutboundCallLogger.TrackAsync` |

`new HttpClient()` is forbidden in `src/` (enforced by test T38).

`IOutboundCallLogger` stays in Infrastructure because every outbound adapter lives there.

## 5. Registration, sinks, configuration

`AddAppLogging`:
1. `ParseMode(config["Logging:Mode"])`.
2. `AddOutboundLogging()`.
3. `services.AddSerilog((sp, cfg) => Configure(cfg, mode, output ?? sp.GetService<ILogEventSink>() ?? CreateOutputSink(config)), preserveStaticLogger: true)`.
4. Register `LogModeReporter` with the parsed mode and raw value.

`AddInfrastructure` calls `AddOutboundLogging()` and attaches the interceptor:

```csharp
services.AddDbContext<AppDbContext>((sp, options) => options
    .UseSqlServer(connectionString)
    .AddInterceptors(sp.GetRequiredService<OutboundDbInterceptor>()));
```

`Program.cs` (Web needs a project reference to Infrastructure):

```csharp
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddAppLogging(builder.Configuration);
var cs = builder.Configuration.GetConnectionString("Default");
if (!string.IsNullOrWhiteSpace(cs)) builder.Services.AddInfrastructure(cs);
var app = builder.Build();
app.UseSerilogRequestLogging(o => o.Logger = app.Services.GetRequiredService<Serilog.ILogger>());   // inbound; path only, hidden in Low
app.MapGet("/", () => "Hello World!");
app.Run();

public partial class Program { }
```

The connection string comes from user secrets, env var or Key Vault, never from a committed file.

**Sinks** (`CreateOutputSink` returns a logger wrapped as a sink, minimum Verbose, disposable; `SanitizingSink` disposes it). Both are wrapped in `WriteTo.Async(..., bufferSize: 10_000, blockWhenFull: false, monitor: new DropMonitor(...))`:
- Console: template `[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext}: {Message:lj} {Properties:j}{NewLine}`
- Rolling file: `CompactJsonFormatter`, daily, 50 MB per file, roll on size, keep 14 files. Default path `logs/aibookstore-.log`. Add `logs/` to `.gitignore`.

`appsettings.json`:

```json
{
  "Logging": {
    "Mode": "Normal",
    "File": { "Enabled": true, "Path": "logs/aibookstore-.log", "RetainedFileCount": 14 }
  },
  "AllowedHosts": "*"
}
```

`appsettings.Development.json`: `{ "Logging": { "Mode": "Verbose" } }`

**Packages**

| Project | Package |
|---|---|
| Infrastructure | `Serilog.Extensions.Hosting` 8.0.0, `Serilog.Sinks.Console` 6.0.0, `Serilog.Sinks.File` 6.0.0, `Serilog.Sinks.Async` 2.1.0, `Serilog.Formatting.Compact` 3.0.0, `Microsoft.Extensions.Http` 8.0.1 |
| Web | `Serilog.AspNetCore` 8.0.3 |
| Web.Tests (new, add to `.sln`) | `Microsoft.AspNetCore.Mvc.Testing` 8.0.11, same xunit packages as the other tests |

## 6. Secrets

Never log, in any mode: secrets, connection strings, SQL parameter values, authorization headers, URL query strings.

- `RedactionEnricher`: replace top-level properties named (ignore case, exact) `Password`, `Secret`, `ClientSecret`, `ApiKey`, `Token`, `AccessToken`, `ConnectionString`, `Authorization` with `***`.
- `SanitizingSink`: exception messages can contain key values and URLs. For any event with an exception, forward a copy with `Exception = null` and a property `ExceptionDetail` holding, for each exception in the chain, the type name, `SqlException.Number` if any, and the stack trace. No `Message`, `Data` or `ToString()`.
- Code review rules: no `ex.Message` as a log argument, no `{@Object}` destructuring of requests, entities or options, no string interpolation in log templates. The enricher does not protect against these.

## 7. Fail-safe rules

`LoggingFailSafe` is the only fallback. It writes to stderr and never calls `ILogger`, `ILogService` or Serilog sinks, so it cannot recurse.

```csharp
public static class LoggingFailSafe
{
    // Sets the writer (default Console.Error) and calls SelfLog.Enable with the same guarded writer.
    public static void Enable(TextWriter? writer = null);

    // "LOGGING FAILURE in {source}: {exception type name}". At most one line per source per 60 s.
    public static void Report(string source, Exception? exception = null);

    internal static void Reset();   // tests; expose with InternalsVisibleTo
}
```

- `Report` and the SelfLog writer swallow their own exceptions (stderr may be closed).
- Never write an exception message. For Serilog's own SelfLog text, keep the first line only, cut to 200 characters.
- `AddAppLogging` calls `Enable()` first. It must not replace a writer that a test already set.

| Where | Rule |
|---|---|
| `LogService<T>` | try/catch around the whole call, report |
| `OutboundCallLogger.Log` | same |
| `SanitizingSink.Emit` | on any error **drop the event**, report. Never forward the unsanitized event |
| `RedactionEnricher.Enrich` | on error report; `SanitizingSink` still runs |
| Interceptor | each callback does its logging in try/catch, then returns the incoming result outside it |
| HTTP handler, `TrackAsync` | see pattern below |
| `CreateOutputSink` | never throws: full sinks, else console only, else a no-op sink |
| `AddSerilog` callback | if `Configure` or resolving the sink throws, report and `WriteTo` a `SanitizingSink` over the console |
| `LogModeReporter.StartAsync` | never throws |
| Shutdown | `SanitizingSink.Dispose` disposes the inner sink in try/catch and waits at most 5 s for the flush |
| `DropMonitor` | `IAsyncLogEventSinkMonitor`; a 30 s timer and `StopMonitoring` report when `DroppedMessagesCount` grew. The timer callback has try/catch (an escaping exception would end the process) |

Pattern for wrapped calls, so that the result and exception of the operation pass through unchanged:

```csharp
T result;
try { result = await action(ct); }
catch (Exception ex) { SafeLog(failure or cancelled, ex); throw; }
SafeLog(success);          // outside the try: a logging error is never counted as a call error
return result;
```

`SafeLog` contains building the `OutboundCall` (target, operation) as well as the call to `Log`. The handler and interceptor guard the call even though `OutboundCallLogger` guards itself, because the interface can be replaced.

Because the sinks are asynchronous and bounded, events are dropped, not queued without limit, when a sink is slow or stuck. A full disk loses file events; the console and the app keep working.

## 8. Tests

No network. Database tests use SQLite in-memory (keep one `SqliteConnection` open, `EnsureCreated`, then clear the sink). HTTP tests set a stub with `ConfigurePrimaryHttpMessageHandler`. Capture with a `CollectingSink : ILogEventSink` passed to `LoggingSetup.Configure`, and `new SerilogLoggerFactory(logger)` where an `ILogger` is needed. This runs the real overrides and redaction.

Tests that touch `LoggingFailSafe` or `SelfLog` share one xunit collection with parallelization disabled, call `Reset()` first and capture stderr with `Enable(new StringWriter())`. Fakes: `ThrowingSink : ILogEventSink` (throws `IOException` with a marker message), `BlockingSink` (waits on an event the test releases), `ThrowingOutboundCallLogger`.

Projects: **A** = Application.Tests, **I** = Infrastructure.Tests, **W** = Web.Tests.

Delete both `UnitTest1.cs` files and both `src/**/Class1.cs` files.

### Repository and DI (write first; they cover existing code)

| # | Proj | Test |
|---|---|---|
| T1 | A | `Story` keeps every assigned property value |
| T2 | I | `AddAsync` persists; verify with a fresh context |
| T3 | I | `GetByIdAsync` returns the story; returns null for a missing id |
| T4 | I | `ListAsync` with null and `""` returns all |
| T5 | I | `ListAsync(ageGroup)` returns only matches; unknown group returns empty |
| T6 | I | `SearchAsync` matches Title, Tags and BodyPreview (theory; use exact case) |
| T7 | I | `SearchAsync`: no match returns empty; `""` returns all |
| T8 | I | `UpdateAsync` persists changes to a detached entity |
| T9 | I | `DeleteAsync` removes an existing story |
| T10 | I | `DeleteAsync` with a missing id does nothing and does not throw |
| T11 | I | `CountAsync` returns 0, then the number added |
| T12 | I | `AddInfrastructure`: `IStoryRepository` resolves to `EfStoryRepository`, one instance per scope |
| T13 | I | `AddInfrastructure`: provider is SqlServer and the options contain `OutboundDbInterceptor` (no connection opened) |

### Modes and pipeline

| # | Proj | Test |
|---|---|---|
| T14 | I | `ParseMode` theory: four names in mixed case and padded |
| T15 | I | null/blank gives Normal, recognised; `"loud"`, `"0"` give Normal, unrecognised |
| T16 | I | Each mode passes exactly the levels in section 1 (theory over Trace, Debug, Information, Warning) |
| T17 | I | A successful outbound event is captured in all four modes |
| T18 | I | `LogModeReporter` warns for an unknown value, not for a blank one |
| T19 | I | `CreateOutputSink` writes JSON to a temp file path; `File:Enabled=false` creates no file |
| T20 | I | `AddAppLogging` with a sink: `ILogService<T>` events of all five methods reach it with the right level, properties and exception |

### Outbound logging

| # | Proj | Test |
|---|---|---|
| T21 | I | In `Low`, one `CountAsync` gives exactly one outbound event with Target, `SELECT`, DurationMs >= 0, Success, and no EF command event |
| T22 | I | Add, Update, Delete log `INSERT`, `UPDATE`, `DELETE` |
| T23 | I | `GetByIdAsync` for an already tracked entity logs nothing (no call made) |
| T24 | I | Failed command (no schema) logs Failure at Error with ErrorType; exception still thrown |
| T25 | I | Failed connection (SQLite path in a missing directory) logs `CONNECT` Failure |
| T26 | I | Commit and rollback each log an event |
| T27 | I | SQL text appears in `Debug` only; a literal in raw SQL is replaced by `'?'` |
| T28 | I | `TrackAsync` success returns the result and logs once |
| T29 | I | `TrackAsync` exception logs Failure and rethrows the same instance; cancellation logs Cancelled |
| T30 | I | HTTP 200 from a factory client logs exactly one event and no `System.Net.Http` event |
| T31 | I | HTTP 404 and 500 log Failure with StatusCode |
| T32 | I | HTTP exception and timeout log Failure; caller cancellation logs Cancelled |
| T33 | I | A retry handler added to the client, two attempts, gives two events |
| T34 | I | Calling `AddOutboundLogging` twice still logs one event per request |

### Secrets

| # | Proj | Test |
|---|---|---|
| T35 | I | In all modes, after add, search and a duplicate-key failure with marker values, no captured message, property or exception contains a marker |
| T36 | I | In all modes, a URL with user info and `?sig=MARKER`, plus an `Authorization` header, leaves no marker (success and failure) |
| T37 | I | Denylisted property names are `***`; an exception message with a marker is removed but its type and stack stay |
| T38 | I | No file under `src/` contains `new HttpClient(` or `EnableSensitiveDataLogging` |
| T39 | W | `WebApplicationFactory` in `Debug`: `GET /?token=MARKER` returns 200 and no event contains the marker |
| T40 | W | In `Normal` a request logs one request event; in `Low` none. No connection string configured, app still starts |

For W, register the `CollectingSink` as `ILogEventSink` in `ConfigureTestServices` and set the mode with `UseSetting("Logging:Mode", ...)`. `AddAppLogging` parses the mode while `Program` runs; check that `UseSetting` is visible at that point.

### Fail-safe

"Unaffected" means: same return value, or the same exception instance, and nothing else thrown. Where a throwing sink is used, also assert that stderr got a `LOGGING FAILURE` or SelfLog line.

| # | Proj | Test |
|---|---|---|
| T41 | I | Throwing sink: all five `ILogService<T>` methods return normally |
| T42 | I | `LogService<T>` over an `ILogger<T>` that throws: no exception, reported |
| T43 | I | Throwing sink: repository add, read and delete are unaffected; a duplicate-key add still throws `DbUpdateException` |
| T44 | I | `ThrowingOutboundCallLogger` in the interceptor: success, failed command, failed connection, commit and rollback are unaffected |
| T45 | I | `ThrowingOutboundCallLogger` in the HTTP handler: the same response instance is returned; the stub's exception and cancellation pass through |
| T46 | I | Throwing sink: `TrackAsync` returns the action's result; a failing action throws its own exception instance |
| T47 | I | Bad template (`"{"`, missing and extra args) does not throw |
| T48 | I | An argument whose `ToString` or property getter throws does not throw, with real console and file sinks |
| T49 | I | `SanitizingSink` fails while sanitizing (exception type whose `StackTrace` override throws): nothing is forwarded, marker absent, reported |
| T50 | I | File path below an existing regular file (unwritable): `CreateOutputSink` and logging do not throw; console still receives events |
| T51 | I | Log file held open with `FileShare.None`: logging does not throw |
| T52 | I | Missing `Logging` section: `Normal`, console only, host starts |
| T53 | I | Invalid `Enabled`, `Path`, `RetainedFileCount` and `Mode` (theory): `Normal` or console only, host starts, reported or warned |
| T54 | I | `ILogEventSink` factory in DI throws: host starts and logs to the console fallback |
| T55 | I | Host with a throwing sink starts and stops cleanly (includes `LogModeReporter` and flush) |
| T56 | I | Sink that blocks on dispose: disposing returns in under 10 s |
| T57 | I | `BlockingSink` behind the async wrapper with a small buffer: 1,000 writes return within 2 s and dropped events are reported |
| T58 | I | `Report` 1,000 times writes one line per source; a throwing `TextWriter` does not throw; output has no exception message marker |
| T59 | W | Throwing sink: `GET /` returns 200 |
| T60 | I | Source scan: no `ILogger<` or `Serilog` under `src/` outside `Infrastructure/Logging` and `Program.cs`; Application has no package references |

T57 needs a seam: `internal static ILogEventSink WrapAsync(Action<LoggerSinkConfiguration> sinks, int bufferSize)`, used by `CreateOutputSink`.

## 9. Coverage

Targets: Application at least 80% line, Infrastructure at least 60% line.

```
dotnet test AIBookstore.sln --collect:"XPlat Code Coverage"
```

Read Application from the Application.Tests report and Infrastructure from the Infrastructure.Tests report (`coverage.cobertura.xml`, `line-rate` per package). Do not average the two reports.

Baseline on 2026-12-31: Application 100% (`Story` only), Infrastructure 0%.

## 10. Fail-safe test decisions (#13)

- SelfLog text never carries an exception message: cut the line at the exception type name, then apply the 200 character limit.
- `Enable(writer)` replaces the writer. `Enable()` keeps the current one, or uses `Console.Error`.
- `Reset()` clears the writer, the per-source throttle and `SelfLog`.
- `Report` before `Enable` writes to `Console.Error`.
- Tests assert the `LOGGING FAILURE in {source}` prefix and the short exception type name only. The 60 s expiry is not tested.

- (#15) `Operation` is the SQL verb only, for example `SELECT`. The `(CommandSource)` suffix in section 3 is dropped.
