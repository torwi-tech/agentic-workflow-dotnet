# Duas abordagens de aprovação

[English](comparison-gates.md) · **Português**

Quando um agente produz um entregável de negócio (aqui, uma peça jurídica), a pergunta relevante é como garantir que uma pessoa aprove antes de qualquer emissão. Este repositório implementa essa garantia de duas formas e as compara com sinceridade. As duas são reais e testadas; nenhuma é declarada vencedora, porque protegem coisas diferentes.

## O problema comum

Uma peça redigida não pode sair do sistema sem aprovação humana, exigência da Resolução CNJ 615 no Judiciário brasileiro. "A gente lembra de conferir" não é garantia. Então onde a aprovação deve morar?

## Abordagem A — Microsoft Agent Framework: `ApprovalRequiredAIFunction` (opt-in, runtime)

O Microsoft Agent Framework (GA, `Microsoft.Agents.AI` 1.10.0) oferece aprovação human-in-the-loop envolvendo uma função-tool:

```csharp
AIFunction emit = new ApprovalRequiredAIFunction(AIFunctionFactory.Create(EmitPleading));
// agent.RunAsync(...) pausa e expõe um ToolApprovalRequestContent;
// o humano aprova via request.CreateResponse(true) e a execução retoma.
```

É a ferramenta certa para um agente com **operações de risco variado**: envolva só as perigosas, deixe as seguras rodarem livres. A aprovação é **granular** (por tool-call) e **oficial**, e o framework cuida do pause/resume e do conteúdo de request/response nativamente. Onde um agente faz muitas coisas e só algumas precisam de gate, travar tudo seria errado, e A se encaixa melhor.

O trade-off é honesto e vale dizer: a aprovação é **opt-in**. O default é sem aprovação, então uma tool sensível que alguém esquece de envolver **auto-invoca**. A responsabilidade de marcar cada operação sensível fica com o desenvolvedor.

O `AgenticWorkflow.Maf` deste repo implementa A fielmente contra a API GA. Os nomes dos tipos diferem dos tutoriais antigos; os que compilam contra o `Microsoft.Agents.AI` 1.10.0 são `ToolApprovalRequestContent`, `AsAIAgent` e `AgentSession`. Um teste `[SkippableFact]` gated por chave roda contra um modelo real e assevera os dois comportamentos, e confere que a tool foi de fato invocada (um flag `ToolWasInvoked`), de modo que "a tool não-envolvida auto-invoca" é verificado, não apenas inferido da ausência de pedido de aprovação: a envolvida pausa e roda após aprovada, a não-envolvida roda sem pausa.

Esta comparação se restringe ao primitivo de aprovação por tool do MAF (`ApprovalRequiredAIFunction`), não ao runtime inteiro do Agent Framework. O MAF também oferece controle de sessão e de fluxo que poderia codificar orquestração ou checkpointing mais amplos; este repo isola a fronteira de aprovação-na-tool porque é o primitivo HITL oficial sendo comparado com o gate estrutural.

## Abordagem B — gate estrutural em tempo de composição (fail-fast)

O core `AgenticWorkflow` põe a garantia no **grafo de tipos**: o `Supervisor` exige um `IHumanGate`, e o registro de DI propositalmente **não tem default**. Um host que esquece de plugar um gate real **falha logo no resolve** em vez de auto-aprovar, e nada chega a `Emitted` exceto pelo gate.

```csharp
services.AddAgenticWorkflow();                    // registra tudo MENOS um gate, de propósito
sp.GetRequiredService<IWorkflowOrchestrator>();   // lança — não há IHumanGate pro Supervisor
```

É a ferramenta certa para um **fluxo regulado com um ponto de emissão obrigatório**, onde "esqueci de configurar" tem que significar "o sistema quebra", não "o sistema emitiu sem revisão". A limitação é o espelho da força de A: é **grosso** (protege a emissão inteira, não operações individuais) e serve a um fluxo explícito e determinístico, não a um agente conversacional.

## Os trade-offs

| Dimensão | A — MAF opt-in | B — gate estrutural |
|---|---|---|
| Onde a garantia mora | runtime (o agente chama a tool) | composição (o DI resolve o grafo) |
| Granularidade | por função / tool | por emissão do entregável |
| Esquecer de configurar | a tool auto-invoca (default: sem aprovação) | o sistema falha no startup |
| Rejeição | volta como contexto pro modelo continuar | encerra o fluxo (`RejectedByHuman`) |
| Melhor para | ações sensíveis variadas dentro de um agente | um ponto de emissão único e regulado |
| Resume / checkpoint | nativo do framework | não se aplica (fluxo determinístico) |
| Acoplamento a framework | o Agent Framework (GA) | nenhum (injeção de dependência pura) |

As duas linhas são observáveis no repo. A demo (`dotnet run --project src/AgenticWorkflow.Demo`) imprime, lado a lado: B lançando no resolve quando o gate é esquecido, e a tool envolvida de A pausando para aprovação enquanto a não-envolvida auto-invoca.

## Como cada lado é evidenciado — e por que não há `eval-results/` aqui

As duas garantias de aprovação deste repositório são evidenciadas de formas diferentes porque são tipos diferentes de propriedade. Essa assimetria é intencional, não uma camada de avaliação faltando.

A afirmação do gate estrutural é binária: o fluxo consegue chegar a `Emitted` sem uma aprovação humana? No caminho de composição suportado, a resposta é não. `AddAgenticWorkflow()` deliberadamente não registra nenhum `IHumanGate` default, então um host que esquece de prover um gate falha logo no resolve; e, dentro do `Supervisor`, `Emitted` só é alcançável depois que `IHumanGate.RequestApprovalAsync(...)` retorna aprovação.

Esse tipo de propriedade não se pontua de forma útil com um golden set. Não há gradiente de “parcialmente aprovado” para medir. A evidência é o grafo de composição/tipos mais os testes: o teste de fail-fast no DI, o caminho aprovado, o caminho rejeitado por humano, e o invariante de que trabalho rejeitado na revisão nunca chega ao gate.

O caminho do Microsoft Agent Framework é evidenciado de outra forma: seus testes asseveram o comportamento de aprovação em runtime ao redor das tools. Uma tool envolvida pausa para aprovação, enquanto uma tool não envolvida é de fato invocada sem pedido de aprovação. Isso demonstra a comparação honestamente: o MAF oferece aprovação granular, oficial, em runtime; o gate estrutural oferece proteção fail-fast ao redor de um ponto de emissão obrigatório.

É por isso que este repositório não tem diretório `eval-results/`, enquanto o companion `lexrag-dotnet` tem. A qualidade de um sistema RAG é gradual e mensurável: recall, faithfulness/groundedness, correção de citação, concordância do juiz. A afirmação central de um gate de aprovação é um invariante: ou o fluxo suportado consegue emitir sem aprovação, ou não consegue. Forçar um harness numérico aqui adicionaria um número sem significado. A evidência honesta deste repositório não é um score de avaliação; é a ausência de um caminho inseguro através do fluxo suportado.

## A leitura honesta

Não são concorrentes; são **camadas que protegem coisas diferentes**. Um sistema real poderia ter as duas: a aprovação por-tool do framework para operações sensíveis dentro de um agente, e um gate estrutural para que a emissão final do entregável jamais escape da revisão. **A aprovação tem mais de um lugar para morar, e a escolha segue o que você precisa garantir.**

Duas honestidades para dizer em voz alta:

- **Fail-fast em tempo de composição é engenharia de software consolidada:** tornar um estado inválido irrepresentável e expor uma dependência faltante no startup. A contribuição aqui é aplicar essa lente à *aprovação humana num fluxo de agente regulado*, não inventar a técnica.
- **O caminho do framework é GA e bem-feito.** Foi implementado aqui contra a API real, creditado pelo que faz melhor (granular, oficial, resume nativo) e testado ao vivo, não caricaturado. Uma comparação só vale se os dois lados estiverem bem construídos.

## Por que isso importa para o setor jurídico brasileiro

A Resolução CNJ 615 enfatiza supervisão humana, transparência, e a auditabilidade e rastreabilidade das fontes de dados, com autoridade humana sobre a saída assistida por IA. Um gate estrutural que não compõe sem um gate transforma essa preocupação de supervisão em **uma propriedade do código**, não um item de checklist que depende de alguém lembrar de marcar uma função. Esse é o valor de B neste domínio, e é por isso que vale mostrar as duas abordagens lado a lado em vez de escolher uma no abstrato. A direção mais ampla (um agente auditável e determinístico num contexto regulado) é defendida em trabalhos como *Deterministic Legal Agents* (arXiv [2510.06002](https://arxiv.org/abs/2510.06002)), usado aqui como influência e referência, não como alegação de convergência independente.
