using AgenticWorkflow.Precedents;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace AgenticWorkflow.Tests;

public sealed class JsonFilePrecedentSourceTests
{
    // The sample JSON is shipped in AgenticWorkflow.csproj as Content CopyToOutputDirectory,
    // so it lands next to the test binary at the same relative path.
    private static string SamplePath =>
        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Precedents", "sample-precedents.json");

    [Fact]
    public async Task Loads_sample_file_and_returns_precedents()
    {
        var source = new JsonFilePrecedentSource(SamplePath);

        var results = await source.FindAsync("prescrição", top: 3);

        results.Should().NotBeEmpty();
        results.Should().AllSatisfy(p =>
        {
            p.Id.Should().NotBeNullOrWhiteSpace();
            p.Summary.Should().NotBeNullOrWhiteSpace();
        });
    }

    [Fact]
    public async Task Returns_top_N_entries_at_most()
    {
        var source = new JsonFilePrecedentSource(SamplePath);

        var results = await source.FindAsync("execução fiscal prescrição", top: 2);

        results.Count.Should().BeLessOrEqualTo(2);
    }

    [Fact]
    public async Task Ranks_relevant_entries_above_unrelated_ones()
    {
        var source = new JsonFilePrecedentSource(SamplePath);

        var results = await source.FindAsync("prescrição intercorrente execução fiscal", top: 3);

        // STJ-Tema-566 mentions "prescrição intercorrente" and "execução fiscal" — should rank first.
        results[0].Id.Should().Be("STJ-Tema-566");
    }

    [Fact]
    public void AddJsonPrecedentSource_registers_over_default_in_memory_source()
    {
        using var sp = new ServiceCollection()
            .AddAgenticWorkflowDemo()
            .AddJsonPrecedentSource(SamplePath)
            .BuildServiceProvider();

        var source = sp.GetRequiredService<IPrecedentSource>();

        source.Should().BeOfType<JsonFilePrecedentSource>();
    }
}
