namespace AgenticWorkflow.HumanGate;

// Approves everything; demo only, never use in production.
public sealed class AutoApproveGate : IHumanGate
{
    public Task<bool> RequestApprovalAsync(WorkflowResult pending, CancellationToken ct = default) => Task.FromResult(true);
}

public sealed class DelegateHumanGate(Func<WorkflowResult, bool> decide) : IHumanGate
{
    public Task<bool> RequestApprovalAsync(WorkflowResult pending, CancellationToken ct = default) => Task.FromResult(decide(pending));
}
