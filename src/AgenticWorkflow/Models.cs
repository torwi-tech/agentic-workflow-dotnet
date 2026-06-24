namespace AgenticWorkflow;

public enum AgentRole { Research, Draft, Review }

public enum WorkflowPhase { Research, Draft, Review, HumanGate, Emitted, Rejected }

// One typed record per orchestration action, in the order they occur.
public sealed record WorkflowStep(WorkflowPhase Phase, int Attempt, string Detail)
{
    public override string ToString() => Attempt > 0
        ? $"{Phase.ToString().ToLowerInvariant()}: {Detail} (attempt {Attempt})"
        : $"{Phase.ToString().ToLowerInvariant()}: {Detail}";
}

public sealed record Precedent(string Id, string Summary);

public sealed record ReviewVerdict(bool Approved, IReadOnlyList<string> Issues)
{
    public static ReviewVerdict Ok() => new(true, []);
    public static ReviewVerdict Reject(params string[] issues) => new(false, issues);
}

public sealed class WorkflowState(string task)
{
    public string Task { get; } = task;
    public IReadOnlyList<Precedent> Precedents { get; set; } = [];
    public string? Research { get; set; }
    public string? Draft { get; set; }
    public ReviewVerdict? Review { get; set; }
    public int DraftAttempts { get; set; }
}

public enum WorkflowStatus { PendingHumanReview, Emitted, RejectedByHuman, RejectedByReview }

public sealed record WorkflowResult(
    string Task,
    string? Draft,
    ReviewVerdict? Review,
    WorkflowStatus Status,
    IReadOnlyList<WorkflowStep> Steps)
{
    // Human-readable projection kept for demo output and string-based consumers.
    public IReadOnlyList<string> TraceLines => Steps.Select(s => s.ToString()).ToList();
}

public sealed class WorkflowOptions
{
    public int MaxDraftAttempts { get; set; } = 2;
}
