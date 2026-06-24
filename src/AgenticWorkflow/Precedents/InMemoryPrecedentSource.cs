namespace AgenticWorkflow.Precedents;

public sealed class InMemoryPrecedentSource(IReadOnlyList<Precedent>? catalog = null) : IPrecedentSource
{
    private readonly IReadOnlyList<Precedent> _catalog = catalog ??
    [
        new("STJ-Tema-566", "Prescrição intercorrente em execução fiscal corre após 1 ano de suspensão (art. 40 LEF)."),
        new("STF-RE-1234", "Prazos processuais contam-se em dias úteis; feriado local exige comprovação no ato."),
        new("CNJ-Res-615", "Uso de IA no Judiciário exige supervisão humana e citação das fontes."),
        new("STJ-Sumula-7", "Não cabe reexame de prova em recurso especial."),
    ];

    public Task<IReadOnlyList<Precedent>> FindAsync(string query, int top, CancellationToken ct = default)
    {
        var terms = query.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var ranked = _catalog
            .Select(p => (p, score: terms.Count(t => p.Summary.ToLowerInvariant().Contains(t))))
            .OrderByDescending(x => x.score)
            .Take(top)
            .Select(x => x.p)
            .ToList();
        return Task.FromResult<IReadOnlyList<Precedent>>(ranked);
    }
}
