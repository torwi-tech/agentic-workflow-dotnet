using AgenticWorkflow.Agents;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgenticWorkflow.Orchestration;

public sealed class Supervisor(
    ResearchAgent research,
    DraftAgent draft,
    ReviewAgent review,
    IHumanGate humanGate,
    WorkflowOptions options,
    ILogger<Supervisor>? logger = null) : IWorkflowOrchestrator
{
    private readonly ILogger _log = logger ?? NullLogger<Supervisor>.Instance;

    public async Task<WorkflowResult> RunAsync(string task, CancellationToken ct = default)
    {
        if (options.MaxDraftAttempts <= 0)
            throw new ArgumentOutOfRangeException(nameof(options.MaxDraftAttempts),
                options.MaxDraftAttempts, "MaxDraftAttempts must be at least 1.");

        var state = new WorkflowState(task);
        var steps = new List<WorkflowStep>();

        ct.ThrowIfCancellationRequested();
        await research.RunAsync(state, ct);
        steps.Add(new WorkflowStep(WorkflowPhase.Research, 0, $"{state.Precedents.Count} precedentes"));

        do
        {
            ct.ThrowIfCancellationRequested();
            await draft.RunAsync(state, ct);
            steps.Add(new WorkflowStep(WorkflowPhase.Draft, state.DraftAttempts, $"tentativa {state.DraftAttempts}"));

            // Structural invariant: no citation means no emission, regardless of which review agent is wired.
            if (state.Draft is null || !state.Draft.Contains("[Fonte:", StringComparison.OrdinalIgnoreCase))
            {
                const string noCitationIssue = "A minuta não cita nenhuma fonte ([Fonte: id]).";
                state.Review = ReviewVerdict.Reject([noCitationIssue]);
                steps.Add(new WorkflowStep(WorkflowPhase.Review, state.DraftAttempts, "revisar (1 pendência) [invariante: sem citação]"));
                _log.LogInformation("Draft {Attempt}: blocked by supervisor — no citation", state.DraftAttempts);
            }
            else
            {
                ct.ThrowIfCancellationRequested();
                await review.RunAsync(state, ct);
                var verdict = state.Review!;
                steps.Add(verdict.Approved
                    ? new WorkflowStep(WorkflowPhase.Review, state.DraftAttempts, "aprovado")
                    : new WorkflowStep(WorkflowPhase.Review, state.DraftAttempts, $"revisar ({verdict.Issues.Count} pendência(s))"));
                _log.LogInformation("Draft {Attempt}: review approved={Approved}", state.DraftAttempts, verdict.Approved);
            }
        }
        while (state.Review is { Approved: false } && state.DraftAttempts < options.MaxDraftAttempts);

        if (state.Review is not { Approved: true })
        {
            steps.Add(new WorkflowStep(WorkflowPhase.Rejected, 0, "rejeitado na revisão (sem aprovação humana)"));
            return new WorkflowResult(task, state.Draft, state.Review, WorkflowStatus.RejectedByReview, steps);
        }

        ct.ThrowIfCancellationRequested();
        var pending = new WorkflowResult(task, state.Draft, state.Review, WorkflowStatus.PendingHumanReview, steps);
        var approved = await humanGate.RequestApprovalAsync(pending, ct);
        steps.Add(approved
            ? new WorkflowStep(WorkflowPhase.HumanGate, 0, "aprovado")
            : new WorkflowStep(WorkflowPhase.HumanGate, 0, "rejeitado"));
        steps.Add(new WorkflowStep(
            approved ? WorkflowPhase.Emitted : WorkflowPhase.Rejected,
            0,
            approved ? "emitido" : "rejeitado pelo humano"));

        return pending with
        {
            Status = approved ? WorkflowStatus.Emitted : WorkflowStatus.RejectedByHuman,
            Steps = steps,
        };
    }
}
