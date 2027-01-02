using AIBookstore.Infrastructure.Books;
using AIBookstore.Application.Books;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using AIBookstore.Application;
using AIBookstore.Application.Logging;
using AIBookstore.Application.Stories;
using AIBookstore.Application.Writing;
using AIBookstore.Infrastructure.Ai;
using AIBookstore.Infrastructure.Logging;
using AIBookstore.Infrastructure.Stories;

namespace AIBookstore.Infrastructure
{
    public static class DependencyInjection
    {
        /// <summary>The Ollama model used unless Ollama:Model names another.</summary>
        public const string DefaultAiModel = "qwen3:14b";

        public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString)
        {
            services.AddOutboundLogging();

            services.AddDbContext<AppDbContext>((sp, options) => options
                .UseSqlServer(connectionString)
                .AddInterceptors(sp.GetRequiredService<OutboundDbInterceptor>()));
            
            services.AddScoped<IStoryRepository, EfStoryRepository>();
            
            return services;
        }

        /// <summary>Ollama on this machine. A URL of any other machine is refused.</summary>
        public static IServiceCollection AddAiClient(this IServiceCollection services, IConfiguration configuration)
        {
            var url = configuration["Ollama:BaseUrl"] is { Length: > 0 } configured
                ? configured
                : "http://localhost:11434";
            if (!Uri.TryCreate(url, UriKind.Absolute, out var baseUrl)
                || (baseUrl.Scheme != Uri.UriSchemeHttp && baseUrl.Scheme != Uri.UriSchemeHttps)
                || !baseUrl.IsLoopback)
            {
                throw new ArgumentException("Ollama:BaseUrl must be a local http address.", nameof(configuration));
            }

            var model = configuration["Ollama:Model"] is { Length: > 0 } name ? name : DefaultAiModel;

            var contextSize = int.TryParse(configuration["Ollama:ContextSize"], out var size) && size > 0 ? size : 16384;

            services.AddOutboundLogging();
            services.AddHttpClient(nameof(OllamaAiClient), client =>
                {
                    client.BaseAddress = baseUrl;
                    client.Timeout = TimeSpan.FromMinutes(10);
                })
                // No redirect or proxy may carry story text elsewhere.
                .ConfigurePrimaryHttpMessageHandler((handler, _) =>
                {
                    if (handler is HttpClientHandler client)
                    {
                        client.AllowAutoRedirect = false;
                        client.UseProxy = false;
                    }
                    else if (handler is SocketsHttpHandler sockets)
                    {
                        sockets.AllowAutoRedirect = false;
                        sockets.UseProxy = false;
                    }
                });
            services.AddTransient<IAiClient>(sp => new OllamaAiClient(
                sp.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(OllamaAiClient)), model, contextSize));

            return services;
        }

        /// <summary>
        /// Story to name-template drafts. Needs a story catalog and an IAiClient.
        /// </summary>
        public static IServiceCollection AddTemplateProposals(this IServiceCollection services, string draftPath)
        {
            var folder = Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(draftPath)));
            if (!folder.Equals("templates-draft", StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException("Drafts go to a folder named templates-draft.", nameof(draftPath));
            }

            services.AddScoped<ITemplateProposalService>(sp =>
                ActivatorUtilities.CreateInstance<TemplateProposalService>(sp, draftPath));

            return services;
        }

        /// <summary>
        /// Writes stories from closed choices. Needs an IAiClient. The default genres are an unapproved
        /// proposal; an IStoryGenreCatalog registered by the caller replaces them.
        /// </summary>
        public static IServiceCollection AddStoryWriter(
            this IServiceCollection services, IConfiguration configuration)
        {
            services.TryAddSingleton<IStoryGenreCatalog, DefaultStoryGenreCatalog>();
            services.AddTransient<IStoryWriter, StoryWriter>();

            return services;
        }

        /// <summary>
        /// The story writer on the paid Anthropic API. Only for a run that asks for it; do not combine with
        /// AddAiClient.
        /// </summary>
        public static IServiceCollection AddClaudeStoryWriter(
            this IServiceCollection services, IConfiguration configuration, string model,
            Action<StoryAttempt>? attemptFinished = null)
        {
            var key = configuration["Anthropic:ApiKey"] is { Length: > 0 } chosen
                ? chosen
                : configuration["ANTHROPIC_API_KEY"];
            if (string.IsNullOrWhiteSpace(key))
            {
                throw new ArgumentException(
                    "No Anthropic API key. Set ANTHROPIC_API_KEY or the user secret Anthropic:ApiKey.");
            }

            if (!Regex.IsMatch(model, @"\Aclaude-[a-z0-9-]+\z"))
            {
                throw new ArgumentException("Use a Claude API model id, such as claude-sonnet-5-6.");
            }

            // Outbound logging keeps method, host, path and status: no headers (the key) and no bodies.
            services.AddOutboundLogging();
            services.AddHttpClient(nameof(AnthropicAiClient), client => client.Timeout = TimeSpan.FromMinutes(10))
                .ConfigurePrimaryHttpMessageHandler(AnthropicAiClient.CreateHandler);
            services.AddTransient<IAiClient>(sp => new AnthropicAiClient(
                sp.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(AnthropicAiClient)), key.Trim(), model));
            services.AddStoryWriter(configuration);
            services.AddSingleton(new StoryWriterOptions { AttemptFinished = attemptFinished });

            return services;
        }

        /// <summary>File-based story catalog. Needs no database.</summary>
        /// <summary>Book pages and their printed sentences; both are stateless.</summary>
        public static IServiceCollection AddBooks(this IServiceCollection services)
        {
            services.AddSingleton<IBookTextSource, ResxBookTextSource>();
            services.AddSingleton<IBookDocumentBuilder, BookDocumentBuilder>();
            return services;
        }

        public static IServiceCollection AddStoryCatalog(
            this IServiceCollection services,
            string libraryPath,
            string? templatePath = null,
            bool allowDrafts = false,
            string? variantPath = null)
        {
            // Registers ILogService<>; safe to call more than once.
            services.AddOutboundLogging();

            services.AddSingleton<IStorySearch, StorySearch>();
            services.AddSingleton<IStoryCatalog>(sp =>
            {
                var log = sp.GetRequiredService<ILogService<FileStoryCatalog>>();
                var library = new FileStoryCatalog(libraryPath, log, allowDrafts, variantPath);
                return templatePath is null
                    ? library
                    : new TemplateStoryCatalog(library, new FileStoryCatalog(templatePath, log, allowDrafts));
            });

            return services;
        }
    }
}