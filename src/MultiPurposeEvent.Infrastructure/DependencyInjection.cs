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

        // ---- ML.NET ----
        services.AddSingleton<RecommenderModelStore>();
        services.AddScoped<IEventRecommender, MlNetEventRecommender>();
        services.AddSingleton<SentimentModelStore>();
        services.AddScoped<ISentimentClassifier, MlNetSentimentClassifier>();

        // ---- Agent memory ----
        services.AddScoped<IConversationStore, PostgresConversationStore>();
        services.AddHostedService<ConversationCleanupService>();

        // ---- Generative AI (Microsoft.Extensions.AI + Azure OpenAI) ----
        var endpoint = new Uri(cfg["Ai:Endpoint"] ?? throw new InvalidOperationException("Ai:Endpoint is required."));
        var apiKey = cfg["Ai:ApiKey"];
        var azure = string.IsNullOrWhiteSpace(apiKey)
            ? new AzureOpenAIClient(endpoint, new DefaultAzureCredential())   // Managed Identity in Azure
            : new AzureOpenAIClient(endpoint, new ApiKeyCredential(apiKey));  // local dev only

        services.AddChatClient(azure.GetChatClient(cfg["Ai:ChatDeployment"]!).AsIChatClient())
            .UseFunctionInvocation(configure: c => c.MaximumIterationsPerRequest = 6) // agent tool loop, capped
            .UseOpenTelemetry()
            .UseLogging();

        services.AddEmbeddingGenerator(
            azure.GetEmbeddingClient(cfg["Ai:EmbeddingDeployment"]!).AsIEmbeddingGenerator());

        // ---- Semantic Kernel (second agent engine) ----
        var chatDeployment = cfg["Ai:ChatDeployment"]!;
        if (string.IsNullOrWhiteSpace(apiKey))
            services.AddAzureOpenAIChatCompletion(chatDeployment, endpoint.AbsoluteUri, new DefaultAzureCredential());
        else
            services.AddAzureOpenAIChatCompletion(chatDeployment, endpoint.AbsoluteUri, apiKey);
        services.AddScoped<IEventAssistant, SemanticKernelAssistant>();

        // ---- MCP client: allow-listed tools from external MCP servers (empty by default) ----
        services.Configure<ExternalMcpOptions>(cfg.GetSection("ExternalMcp"));
        services.AddSingleton<IExternalToolProvider, McpToolProvider>();

        return services;
    }
}
