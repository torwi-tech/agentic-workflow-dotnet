using AgenticWorkflow.Maf;
using FluentAssertions;
using Xunit;

namespace AgenticWorkflow.Maf.Tests;

// The MAF approval path is key-gated: these tests skip without a real Azure model (appsettings.secrets.local.json),
// like the lexrag-dotnet LlmJudge test skips without a key. The assertions are behavioral rather than fixed
// scores. A wrapped sensitive tool pauses for approval; an unwrapped one is invoked without an approval request
// (ToolWasInvoked confirms it ran, rather than the model skipping the call).
public sealed class MafApprovalTests
{
    private static readonly AzureConfig? Config = MafAzureConfig.TryLoad();

    [SkippableFact]
    public async Task Wrapped_sensitive_tool_pauses_for_human_approval()
    {
        Skip.If(Config is null, "No Azure key configured; the MAF approval path is key-gated by design.");

        var result = await MafApprovalDemo.RunAsync(
            Config!.Endpoint, Config.Key, Config.ChatDeployment,
            requireApprovalForEmit: true, approve: _ => true);

        result.ApprovalWasRequested.Should().BeTrue();
        result.ToolWasInvoked.Should().BeTrue();   // approved -> the tool runs after the gate
    }

    [SkippableFact]
    public async Task Unwrapped_sensitive_tool_auto_invokes_without_approval()
    {
        Skip.If(Config is null, "No Azure key configured; the MAF approval path is key-gated by design.");

        var result = await MafApprovalDemo.RunAsync(
            Config!.Endpoint, Config.Key, Config.ChatDeployment,
            requireApprovalForEmit: false, approve: _ => true);

        result.ApprovalWasRequested.Should().BeFalse();
        result.ToolWasInvoked.Should().BeTrue();   // confirms the tool actually ran (not that the model skipped calling it)
    }
}
