using AgenticWorkflow;
using AgenticWorkflow.Agents;
using AgenticWorkflow.Ai;
using Microsoft.Extensions.DependencyInjection;
using AgenticWorkflow.HumanGate;
using AgenticWorkflow.Orchestration;
using AgenticWorkflow.Precedents;
using FluentAssertions;

namespace AgenticWorkflow.Tests;

public class WorkflowTests
{
    private const string Task = "Elaborar manifestação sobre prescrição intercorrente";

    private static (ResearchAgent r, DraftAgent d) CannedResearchAndDraft()
    {
        var chat = new CannedAgentChatClient();
        return (new ResearchAgent(chat, new InMemoryPrecedentSource()), new DraftAgent(chat));
    }

    [Fact]
    public async Task Happy_path_runs_all_agents_and_is_emitted_after_human_approval()
    {
        var (r, d) = CannedResearchAndDraft();
        var supervisor = new Supervisor(r, d, new ReviewAgent(new CannedAgentChatClient()),
            new AutoApproveGate(), new WorkflowOptions());

        var result = await supervisor.RunAsync(Task);

        result.Status.Should().Be(WorkflowStatus.Emitted);
        result.Draft.Should().Contain("[Fonte:");
        result.Review!.Approved.Should().BeTrue();
        result.Steps.Should().Contain(s => s.Phase == WorkflowPhase.Research);
    }

    [Fact]
    public async Task Human_rejection_blocks_emission()
    {
        var (r, d) = CannedResearchAndDraft();
        var supervisor = new Supervisor(r, d, new ReviewAgent(new CannedAgentChatClient()),
            new DelegateHumanGate(_ => false), new WorkflowOptions());

        var result = await supervisor.RunAsync(Task);

        result.Status.Should().Be(WorkflowStatus.RejectedByHuman);
    }

    [Fact]
    public async Task Review_rejection_triggers_a_redraft_then_approval()
    {
        var (r, d) = CannedResearchAndDraft();
        var reviewCalls = 0;
        var reviewClient = new FuncChatClient(_ =>
            (reviewCalls++ == 0) ? "VEREDITO: REVISAR\n- corrija a fundamentação" : "VEREDITO: APROVADO");

        var supervisor = new Supervisor(r, d, new ReviewAgent(reviewClient),
            new AutoApproveGate(), new WorkflowOptions { MaxDraftAttempts = 2 });

        var result = await supervisor.RunAsync(Task);

        result.Status.Should().Be(WorkflowStatus.Emitted);
        result.Steps.Should().Contain(s => s.Phase == WorkflowPhase.Draft && s.Attempt == 2);
        reviewClient.CallCount.Should().Be(2);
    }

    [Fact]
    public async Task Persistent_review_rejection_stops_at_max_attempts_without_human_gate()
    {
        var (r, d) = CannedResearchAndDraft();
        var gateCalled = false;
        var alwaysReject = new FuncChatClient(_ => "VEREDITO: REVISAR\n- ainda incoerente");

        var supervisor = new Supervisor(r, d, new ReviewAgent(alwaysReject),
            new DelegateHumanGate(_ => { gateCalled = true; return true; }),
            new WorkflowOptions { MaxDraftAttempts = 2 });

        var result = await supervisor.RunAsync(Task);

        result.Status.Should().Be(WorkflowStatus.RejectedByReview);
        gateCalled.Should().BeFalse();
        alwaysReject.CallCount.Should().Be(2);
    }

    [Fact]
    public async Task Research_agent_populates_precedents_and_notes()
    {
        var chat = new CannedAgentChatClient();
        var agent = new ResearchAgent(chat, new InMemoryPrecedentSource());
        var state = new WorkflowState(Task);

        await agent.RunAsync(state);

        state.Precedents.Should().NotBeEmpty();
        state.Research.Should().NotBeNullOrWhiteSpace();
        state.Research.Should().Contain("[Fonte:");
    }

    [Fact]
    public async Task Review_rejects_an_uncited_draft_without_consulting_the_model()
    {
        var alwaysApprove = new FuncChatClient(_ => "VEREDITO: APROVADO");
        var review = new ReviewAgent(alwaysApprove);
        var state = new WorkflowState(Task) { Research = "nota de pesquisa", Draft = "MINUTA sem nenhuma citação." };

        await review.RunAsync(state);

        state.Review!.Approved.Should().BeFalse();
        alwaysApprove.CallCount.Should().Be(0);
    }

    [Fact]
    public void Core_registration_without_human_gate_fails_at_resolution()
    {
        using var sp = new ServiceCollection().AddAgenticWorkflow().BuildServiceProvider();
        var act = () => sp.GetRequiredService<IWorkflowOrchestrator>();
        act.Should().Throw<System.InvalidOperationException>();
    }

    // FIX 1 — verdict parse anchored to VEREDITO: line
    [Fact]
    public async Task Review_approves_when_prose_mentions_revisar_but_verdict_line_says_APROVADO()
    {
        var (r, d) = CannedResearchAndDraft();
        // Prose contains "revisar" but the VEREDITO: line says APROVADO.
        var client = new FuncChatClient(_ =>
            "Não há nada a revisar aqui.\nVEREDITO: APROVADO");

        var supervisor = new Supervisor(r, d, new ReviewAgent(client),
            new AutoApproveGate(), new WorkflowOptions());

        var result = await supervisor.RunAsync(Task);

        result.Status.Should().Be(WorkflowStatus.Emitted);
        result.Review!.Approved.Should().BeTrue();
    }

    // FIX 2 — cancellation is honoured
    [Fact]
    public async Task Pre_cancelled_token_causes_OperationCanceledException_before_emission()
    {
        var (r, d) = CannedResearchAndDraft();
        var supervisor = new Supervisor(r, d, new ReviewAgent(new CannedAgentChatClient()),
            new AutoApproveGate(), new WorkflowOptions());

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var act = () => supervisor.RunAsync(Task, cts.Token);
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    // FIX 3 — Supervisor blocks uncited draft even when review agent always approves
    [Fact]
    public async Task Supervisor_blocks_uncited_draft_even_when_review_always_approves()
    {
        var (r, _) = CannedResearchAndDraft();
        // Draft agent that strips citations from its output.
        var noCiteDraft = new DraftAgent(new FuncChatClient(_ => "Minuta sem nenhuma citação."));
        var alwaysApprovingReview = new FuncChatClient(_ => "VEREDITO: APROVADO");
        var gateCalled = false;

        var supervisor = new Supervisor(r, noCiteDraft, new ReviewAgent(alwaysApprovingReview),
            new DelegateHumanGate(_ => { gateCalled = true; return true; }),
            new WorkflowOptions { MaxDraftAttempts = 1 });

        var result = await supervisor.RunAsync(Task);

        result.Status.Should().Be(WorkflowStatus.RejectedByReview);
        gateCalled.Should().BeFalse();
        alwaysApprovingReview.CallCount.Should().Be(0, "supervisor must block before consulting review model");
    }

    // FIX 4 — MaxDraftAttempts boundary
    [Fact]
    public async Task MaxDraftAttempts_of_1_allows_exactly_one_attempt()
    {
        var (r, d) = CannedResearchAndDraft();
        var callCount = 0;
        var reviewClient = new FuncChatClient(_ => { callCount++; return "VEREDITO: APROVADO"; });

        var supervisor = new Supervisor(r, d, new ReviewAgent(reviewClient),
            new AutoApproveGate(), new WorkflowOptions { MaxDraftAttempts = 1 });

        var result = await supervisor.RunAsync(Task);

        result.Status.Should().Be(WorkflowStatus.Emitted);
        callCount.Should().Be(1);
    }

    [Fact]
    public async Task MaxDraftAttempts_of_zero_or_less_throws_ArgumentOutOfRangeException()
    {
        var (r, d) = CannedResearchAndDraft();
        var supervisor = new Supervisor(r, d, new ReviewAgent(new CannedAgentChatClient()),
            new AutoApproveGate(), new WorkflowOptions { MaxDraftAttempts = 0 });

        var act = () => supervisor.RunAsync(Task);
        await act.Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    // TASK 2 -- golden-trace order: happy path
    // Guards the thesis that the sequence is deterministic and ordered. Any reordering in Supervisor
    // will fail this assertion before it reaches review.
    [Fact]
    public async Task Happy_path_trace_phases_are_in_exact_order()
    {
        var (r, d) = CannedResearchAndDraft();
        var supervisor = new Supervisor(r, d, new ReviewAgent(new CannedAgentChatClient()),
            new AutoApproveGate(), new WorkflowOptions());

        var result = await supervisor.RunAsync(Task);

        var phases = result.Steps.Select(s => s.Phase).ToList();
        phases.Should().Equal(
            WorkflowPhase.Research,
            WorkflowPhase.Draft,
            WorkflowPhase.Review,
            WorkflowPhase.HumanGate,
            WorkflowPhase.Emitted);
    }

    // TASK 2 -- golden-trace order: redraft path
    // One rejection causes a second Draft+Review cycle before the gate.
    [Fact]
    public async Task Redraft_path_trace_phases_are_in_exact_order()
    {
        var (r, d) = CannedResearchAndDraft();
        var reviewCalls = 0;
        var reviewClient = new FuncChatClient(_ =>
            (reviewCalls++ == 0) ? "VEREDITO: REVISAR\n- corrija a fundamentação" : "VEREDITO: APROVADO");

        var supervisor = new Supervisor(r, d, new ReviewAgent(reviewClient),
            new AutoApproveGate(), new WorkflowOptions { MaxDraftAttempts = 2 });

        var result = await supervisor.RunAsync(Task);

        var phases = result.Steps.Select(s => s.Phase).ToList();
        phases.Should().Equal(
            WorkflowPhase.Research,
            WorkflowPhase.Draft,
            WorkflowPhase.Review,
            WorkflowPhase.Draft,
            WorkflowPhase.Review,
            WorkflowPhase.HumanGate,
            WorkflowPhase.Emitted);
    }

    // TASK 3 -- human gate receives the actual drafted content
    // IHumanGate.RequestApprovalAsync is handed a WorkflowResult whose Draft is the text produced by
    // the draft agent, not null and not empty. Guards against a regression where the gate is invoked
    // with a blank payload.
    [Fact]
    public async Task Human_gate_receives_non_empty_draft_payload()
    {
        var (r, d) = CannedResearchAndDraft();
        WorkflowResult? captured = null;
        var capturingGate = new DelegateHumanGate(pending =>
        {
            captured = pending;
            return true;
        });

        var supervisor = new Supervisor(r, d, new ReviewAgent(new CannedAgentChatClient()),
            capturingGate, new WorkflowOptions());

        await supervisor.RunAsync(Task);

        captured.Should().NotBeNull();
        captured!.Draft.Should().NotBeNullOrWhiteSpace();
        captured.Draft.Should().Contain("[Fonte:");
        captured.Review!.Approved.Should().BeTrue();
    }

    // TASK 4 -- CannedRedraftChatClient exercises the redraft loop
    // Proves the shipped deterministic client (not FuncChatClient) actually produces two Draft steps
    // so the demo output is grounded in a tested code path.
    [Fact]
    public async Task CannedRedraftClient_produces_two_draft_attempts_and_emits()
    {
        var chat = new CannedRedraftChatClient();
        var r = new ResearchAgent(chat, new InMemoryPrecedentSource());
        var d = new DraftAgent(chat);
        var rev = new ReviewAgent(chat);
        var supervisor = new Supervisor(r, d, rev,
            new AutoApproveGate(), new WorkflowOptions { MaxDraftAttempts = 2 });

        var result = await supervisor.RunAsync(Task);

        result.Status.Should().Be(WorkflowStatus.Emitted);
        result.Steps.Count(s => s.Phase == WorkflowPhase.Draft).Should().Be(2);
        result.Steps.Select(s => s.Phase).Should().ContainInOrder(
            WorkflowPhase.Draft, WorkflowPhase.Review, WorkflowPhase.Draft, WorkflowPhase.Review);
        result.Draft.Should().Contain("[Fonte:");
    }
}
