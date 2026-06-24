namespace AgenticWorkflow;

public interface IAgent
{
    AgentRole Role { get; }
    Task<string> RunAsync(WorkflowState state, CancellationToken ct = default);
}

public interface IPrecedentSource
{
    Task<IReadOnlyList<Precedent>> FindAsync(string query, int top, CancellationToken ct = default);
}

public interface IHumanGate
{
    Task<bool> RequestApprovalAsync(WorkflowResult pending, CancellationToken ct = default);
}

public interface IWorkflowOrchestrator
{
    Task<WorkflowResult> RunAsync(string task, CancellationToken ct = default);
}
