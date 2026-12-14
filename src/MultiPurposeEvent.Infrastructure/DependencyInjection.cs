using System.ClientModel;
using Azure.AI.OpenAI;
using Azure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.SemanticKernel;
using MultiPurposeEvent.Application.Abstractions;
using MultiPurposeEvent.Infrastructure.Ai;
using MultiPurposeEvent.Infrastructure.Ml;
using MultiPurposeEvent.Infrastructure.Persistence;
using OpenAI;
using Pgvector.EntityFrameworkCore;

namespace MultiPurposeEvent.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration cfg)
    {
        // ---- Database (PostgreSQL + pgvector) ----
        services.AddDbContext<AppDbContext>(o =>
            o.UseNpgsql(cfg.GetConnectionString("Default"), n => n.UseVector()));

        services.AddScoped<IEventCatalog, EventCatalog>();
        services.AddScoped<IFeedbackRepository, FeedbackRepository>();
        services.AddScoped<IInteractionRepository, InteractionRepository>();
        services.AddScoped<IKnowledgeStore, PgVectorKnowledgeStore>();
        services.AddScoped<IQuestionSourceRetriever, QuestionSourceRetriever>();

        // ---- ML.NET ----
        services.AddSingleton<RecommenderModelStore>();
        services.AddScoped<IEventRecommender, MlNetEventRecommender>();
        services.AddSingleton<SentimentModelStore>();
        services.AddScoped<ISentimentClassifier, MlNetSentimentClassifier>();

        // ---- Agent memory ----
        services.AddScoped<IConversationStore, PostgresConversationStore>();
        services.AddHostedService<ConversationCleanupService>();

        // ---- Generative AI ----
        var provider = cfg["Ai:Provider"] ?? "AzureOpenAI";
        var chatDeployment = cfg["Ai:ChatDeployment"];
        var embeddingDeployment = cfg["Ai:EmbeddingDeployment"];
        if (string.IsNullOrWhiteSpace(chatDeployment) || string.IsNullOrWhiteSpace(embeddingDeployment))
            throw new InvalidOperationException("Ai:ChatDeployment and Ai:EmbeddingDeployment are required.");

        IChatClient chat;
        IEmbeddingGenerator<string, Embedding<float>> embedder;
        if (provider.Equals("Ollama", StringComparison.OrdinalIgnoreCase))
        {
            if (!Uri.TryCreate(cfg["Ai:Endpoint"], UriKind.Absolute, out var localEndpoint) ||
                localEndpoint.Scheme != Uri.UriSchemeHttp || !localEndpoint.IsLoopback ||
                !localEndpoint.AbsolutePath.TrimEnd('/').Equals("/v1", StringComparison.Ordinal))
                throw new InvalidOperationException("Ollama requires a loopback HTTP Ai:Endpoint ending in /v1/.");
            var local = new OpenAIClient(new ApiKeyCredential("ollama"), new OpenAIClientOptions { Endpoint = localEndpoint });
            chat = local.GetChatClient(chatDeployment).AsIChatClient();
            embedder = new FixedDimensionEmbeddingGenerator(local.GetEmbeddingClient(embeddingDeployment).AsIEmbeddingGenerator(), AppDbContext.EmbeddingDimensions);
            services.AddOpenAIChatCompletion(chatDeployment, local);
        }
        else if (provider.Equals("AzureOpenAI", StringComparison.OrdinalIgnoreCase))
        {
            var endpoint = new Uri(cfg["Ai:Endpoint"] ?? throw new InvalidOperationException("Ai:Endpoint is required."));
            var apiKey = cfg["Ai:ApiKey"];
            var azure = string.IsNullOrWhiteSpace(apiKey)
                ? new AzureOpenAIClient(endpoint, new DefaultAzureCredential())
                : new AzureOpenAIClient(endpoint, new ApiKeyCredential(apiKey));
            chat = azure.GetChatClient(chatDeployment).AsIChatClient();
            embedder = azure.GetEmbeddingClient(embeddingDeployment).AsIEmbeddingGenerator();
            if (string.IsNullOrWhiteSpace(apiKey))
                services.AddAzureOpenAIChatCompletion(chatDeployment, endpoint.AbsoluteUri, new DefaultAzureCredential());
            else
                services.AddAzureOpenAIChatCompletion(chatDeployment, endpoint.AbsoluteUri, apiKey);
        }
        else
            throw new InvalidOperationException("Ai:Provider must be AzureOpenAI or Ollama.");

        services.AddChatClient(chat)
            .UseFunctionInvocation(configure: c => c.MaximumIterationsPerRequest = 6)
            .UseOpenTelemetry();
        services.AddEmbeddingGenerator(embedder);
        services.AddScoped<IEventAssistant, SemanticKernelAssistant>();

        // ---- MCP client: allow-listed tools from external MCP servers (empty by default) ----
        services.Configure<ExternalMcpOptions>(cfg.GetSection("ExternalMcp"));
        services.AddSingleton<IExternalToolProvider, McpToolProvider>();

        return services;
    }
}
