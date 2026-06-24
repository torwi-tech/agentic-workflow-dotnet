using AgenticWorkflow.Agents;
using AgenticWorkflow.Ai;
using AgenticWorkflow.HumanGate;
using AgenticWorkflow.Orchestration;
using AgenticWorkflow.Precedents;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace AgenticWorkflow;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddAgenticWorkflow(this IServiceCollection services, WorkflowOptions? options = null)
    {
        services.AddSingleton(options ?? new WorkflowOptions());
        services.AddSingleton<IChatClient, CannedAgentChatClient>();
        services.AddSingleton<IPrecedentSource, InMemoryPrecedentSource>();

        services.AddSingleton<ResearchAgent>();
        services.AddSingleton<DraftAgent>();
        services.AddSingleton<ReviewAgent>();

        // No IHumanGate default on purpose: a production host MUST register a real gate, so a
        // forgotten registration fails fast at resolve time instead of silently auto-approving.
        services.AddSingleton<IWorkflowOrchestrator, Supervisor>();
        return services;
    }

    // Opt-in convenience for demos/tests: wires the auto-approving gate explicitly.
    public static IServiceCollection AddAgenticWorkflowDemo(this IServiceCollection services, WorkflowOptions? options = null)
        => services.AddAgenticWorkflow(options).AddSingleton<IHumanGate, AutoApproveGate>();

    // Opt-in: replaces the default InMemoryPrecedentSource with a JSON-file-backed adapter.
    // Call after AddAgenticWorkflow / AddAgenticWorkflowDemo.
    public static IServiceCollection AddJsonPrecedentSource(this IServiceCollection services, string filePath)
    {
        services.AddSingleton<IPrecedentSource>(_ => new JsonFilePrecedentSource(filePath));
        return services;
    }
}
