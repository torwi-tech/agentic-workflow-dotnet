# Agentic Workflow

[English](README.md) · **Português**

> Time multi-agente em .NET 8. Um supervisor orquestra agentes de Pesquisa, Redação e Revisão para produzir um entregável de negócio, e um gate humano obrigatório torna estruturalmente impossível emitir qualquer coisa sem aprovação.

[![CI](https://github.com/torwi-tech/agentic-workflow-dotnet/actions/workflows/ci.yml/badge.svg)](https://github.com/torwi-tech/agentic-workflow-dotnet/actions/workflows/ci.yml)
![.NET](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet&logoColor=white)
![C#](https://img.shields.io/badge/C%23-12-239120?logo=csharp&logoColor=white)
![Runs offline](https://img.shields.io/badge/runs-no%20key-informational)

Um supervisor coordena um time de agentes especializados (Pesquisa, Redação, Revisão) para transformar um único pedido de negócio num produto de trabalho, aqui uma peça jurídica, e uma pessoa precisa aprovar antes que algo seja emitido. A orquestração é explícita e determinística em código, toda chamada a modelo fica atrás de uma porta, e o sistema inteiro compila, testa e roda sem chave de API e sem Docker.

É um proof-of-concept. O build e a suíte completa de testes rodam offline contra fakes determinísticos. Os provedores reais (Azure OpenAI / OpenAI, uma fonte de precedentes via RAG, uma fila de aprovação de verdade) entram por substituição de registros no DI, e os agentes não mudam.

## Índice

- [Por que o gate humano importa](#por-que-o-gate-humano-importa)
- [Duas abordagens de aprovação](#duas-abordagens-de-aprovação)
- [Destaques](#destaques)
- [Arquitetura](#arquitetura)
- [Stack](#stack)
- [Começando](#começando)
- [Estrutura do projeto](#estrutura-do-projeto)
- [O que é real vs. fake](#o-que-é-real-vs-fake)
- [Testes](#testes)
- [Decisões de arquitetura](#decisões-de-arquitetura)
- [Documentação](#documentação)
- [Escopo e limitações](#escopo-e-limitações)
- [Como construí isto, e o que eu mudaria](#como-construí-isto-e-o-que-eu-mudaria)
- [Projeto irmão](#projeto-irmão)
- [Referências](#referências)

## Por que o gate humano importa

Quando agentes produzem um entregável de negócio, e não ferramental de dev, autonomia total é o alvo errado. Uma peça jurídica redigida precisa ser revisada por uma pessoa antes de sair do sistema, então aqui a revisão está embutida na estrutura, em vez de ficar a cargo de convenção. O workflow só chega a `Emitted` depois que um `IHumanGate` devolve aprovação, e o setup de injeção de dependência não registra gate default de propósito: um host que esquece de plugar um falha logo no resolve, em vez de auto-aprovar em silêncio. É assim que o projeto trata as preocupações de supervisão humana e rastreabilidade das fontes que a Resolução CNJ 615 levanta para IA no Judiciário brasileiro.

## Duas abordagens de aprovação

O gate estrutural acima é uma forma de garantir a aprovação, e não é a única. O Microsoft Agent Framework oferece human-in-the-loop via `ApprovalRequiredAIFunction`: opt-in, por tool, decidido em runtime. Este repo implementa esse caminho também, fielmente contra a API GA, num projeto isolado `AgenticWorkflow.Maf`, e compara os dois com sinceridade:

- **Gate estrutural (este core)**: tempo de composição, fail-fast. Esqueça o gate e o sistema falha no resolve. Grosso, mas nenhuma emissão escapa da revisão.
- **MAF `ApprovalRequiredAIFunction`**: runtime, opt-in por tool. Granular e oficial, mas uma tool sensível deixada sem envolver auto-invoca.

Os dois funcionam como camadas que se somam. A comparação completa (a tabela de trade-offs, o enquadramento regulado e uma demo ao vivo dos dois) está em [`Docs/comparacao-gates.md`](Docs/comparacao-gates.md). O caminho MAF precisa de um modelo real (`Microsoft.Agents.AI` 1.10.0, GA), então a demo e o teste `[SkippableFact]` são gated por chave e isolados no projeto `.Maf`, o que deixa o core keyless e intocado.

## Destaques

- Nada chega a `Emitted` sem aprovação de um `IHumanGate`. O setup de DI não registra gate default de propósito, então um host que esquece de plugar um falha logo no resolve, em vez de auto-aprovar. A garantia está na ausência de um default, não numa flag que alguém precisa lembrar de marcar.
- Um supervisor conduz os agentes de Pesquisa, Redação e Revisão por uma sequência explícita: primeiro a pesquisa, depois um laço de redação/revisão limitado por `MaxDraftAttempts` (default 2), e por fim o gate humano.
- As citações atravessam a execução inteira: as notas de pesquisa carregam citações `[Fonte: id]`, a redação usa só a pesquisa e leva essas citações adiante, e o Supervisor garante como invariante que nenhum rascunho sem citação chega ao gate humano, independente de qual agente de revisão está registrado. A *presença* da citação é uma garantia do orquestrador; se a citação é a correta fica como tarefa de revisão.
- Cada agente é um papel fino sobre o `IChatClient` do `Microsoft.Extensions.AI`, a abstração em que o Semantic Kernel e o Microsoft Agent Framework se apoiam, então o mesmo formato encaixa na orquestração deles sem acoplar a uma API de preview.
- A sequência é código determinístico, não um laço guiado pelo modelo, então toda execução é reproduzível e o caminho de decisão fica registrado num trace de passos.
- Fakes determinísticos in-process ficam atrás de cada porta (modelo de chat, fonte de precedentes, gate), então o build e a suíte completa rodam sem chave e sem Docker. Os provedores reais entram por substituição de registros no DI.

## Arquitetura

```mermaid
flowchart TB
    IN(["task"]) --> SUP["Supervisor"]
    SUP --> RES["Research agent"]
    RES --> DRA["Draft agent"]
    DRA --> REV["Review agent"]
    REV -- "revise (up to MaxDraftAttempts)" --> DRA
    REV --> GATE{"Human gate"}
    GATE -- approved --> EM(["Emitted"])
    GATE -- rejected --> RJ(["RejectedByHuman"])
    REV -- "rejected after cap" --> RR(["RejectedByReview"])
```

A orquestração é uma sequência determinística e auditável em código: pesquisa, depois um laço de redação/revisão limitado por `MaxDraftAttempts`, e então o gate humano. Não é um laço inteiramente guiado pelo modelo, porque um workflow jurídico precisa ser reproduzível e revisável. Cada agente é um papel fino sobre um `IChatClient`, então o mesmo formato encaixa no Semantic Kernel e no Microsoft Agent Framework sem acoplar a uma API de preview. Toda chamada a modelo, a fonte de precedentes e o gate humano ficam atrás de portas com fakes determinísticos in-process, que é o que deixa o build e a suíte completa rodarem offline.

Desfechos: `Emitted` (humano aprovou), `RejectedByHuman` (humano recusou) e `RejectedByReview` (a revisão nunca aprovou dentro do limite de tentativas, então o gate humano nem é alcançado).

## Stack

| Preocupação | Escolha |
|---|---|
| Linguagem / runtime | .NET 8 (C# 12) |
| Abstração de agente | `Microsoft.Extensions.AI` (`IChatClient`) |
| Composição | `Microsoft.Extensions.DependencyInjection` + `Microsoft.Extensions.Logging` |
| Modelo de chat | `IChatClient` determinístico canned (keyless); Azure OpenAI / OpenAI real por configuração |
| Fonte de precedentes | catálogo em memória; troque por uma fonte via RAG atrás da porta |
| Testes | xUnit + FluentAssertions |

Construído com o SDK .NET 10, mirando `net8.0`.

## Começando

Pré-requisito: SDK .NET 8 (ou o SDK .NET 10, já que o projeto mira `net8.0`). Sem chave, sem Docker.

```bash
# Roda a demo: as duas abordagens de aprovação lado a lado (gate estrutural keyless; MAF key-gated)
dotnet run --project src/AgenticWorkflow.Demo

# Testes (ordem da orquestração, redraft após recusa, limite de tentativas, gate humano)
dotnet test
```

A demo roda a mesma task pelas duas abordagens de aprovação (ver [Duas abordagens de aprovação](#duas-abordagens-de-aprovação)):

```
Path 1 — gate estrutural (DI fail-fast), keyless
  forgot the gate -> throws at resolve (InvalidOperationException) — cannot auto-approve
  with gate (happy path) -> Emitted  (research -> draft -> review: approved -> human gate: approved)
  with gate (redraft)    -> Emitted  (duas tentativas de redação antes da aprovação)
  with gate (rejected)   -> RejectedByHuman  (revisão aprovou; gate humano recusou — nada emitido)

Path 2 — MAF ApprovalRequiredAIFunction (opt-in por tool), runtime
  (sem chave — o Path 1 não precisa; adicione appsettings.secrets.local.json para ligar o Path 2)
```

Com uma chave, o Path 2 mostra a tool sensível envolvida pausando para aprovação e a não-envolvida auto-invocando. Nada chega a `Emitted` no Path 1 sem o gate, e as citações fluem da pesquisa para a redação (por exemplo `[Fonte: STJ-Tema-566]`).

### Usar como biblioteca

```csharp
services.AddAgenticWorkflow();          // canned IChatClient + in-memory precedents (keyless)
                                        // NOTE: registers no IHumanGate on purpose — wire a real one
var orchestrator = sp.GetRequiredService<IWorkflowOrchestrator>();
var result = await orchestrator.RunAsync("Elaborar manifestação sobre prescrição intercorrente");
// result.Status (Emitted / RejectedByHuman / RejectedByReview), result.Draft, result.Trace
```

Para demos e testes, `AddAgenticWorkflowDemo()` é um opt-in que também pluga um gate que aprova automaticamente.

### Com componentes reais

Muda só o registro. Os agentes e o supervisor continuam os mesmos:

- Modelo real: registre um `IChatClient` real (Azure OpenAI / OpenAI) no lugar do cliente canned.
- Pesquisa real: registre um `IPrecedentSource` apoiado em retrieval (RAG) em vez do catálogo em memória, por exemplo o companion [lexrag-dotnet](https://github.com/torwi-tech/lexrag-dotnet).
- Aprovação real: registre um `IHumanGate` que de fato pergunta a uma pessoa ou posta numa fila de aprovação, em vez do gate que auto-aprova.

## Estrutura do projeto

```
src/
  AgenticWorkflow/
    Abstractions.cs                        ports: IAgent, IPrecedentSource, IHumanGate, IWorkflowOrchestrator
    Models.cs                              WorkflowState, WorkflowResult, ReviewVerdict, WorkflowStatus
    Agents/Agents.cs                       ResearchAgent / DraftAgent / ReviewAgent over IChatClient
    Orchestration/Supervisor.cs            explicit research -> (draft <-> review) -> human gate
    Precedents/InMemoryPrecedentSource.cs  catálogo em memória (troque por RAG)
    Precedents/JsonFilePrecedentSource.cs  adaptador baseado em arquivo; substituto direto de IPrecedentSource (ADR-0006)
    HumanGate/HumanGates.cs               AutoApproveGate (demo) e DelegateHumanGate
    Ai/CannedAgentChatClient.cs            IChatClient determinístico keyless para os três papéis
    ServiceCollectionExtensions.cs         wiring do DI (sem IHumanGate default por design)
  AgenticWorkflow.Demo/                   demo console: caminho feliz, redraft e caminho rejeitado pelo humano
  AgenticWorkflow.Maf/                    demo MAF ApprovalRequiredAIFunction (key-gated, isolado)
tests/
  AgenticWorkflow.Tests/                  suíte xUnit sobre a orquestração e o gate
  AgenticWorkflow.Maf.Tests/              testes de aprovação com modelo real (key-gated, pulável)
```

## O que é real vs. fake

Real: a orquestração do supervisor (a sequência, o laço de redação/revisão, o limite de tentativas), o gate humano que bloqueia a emissão, a propagação de citações da pesquisa para a redação, a rejeição estrutural de um rascunho sem citação (garantida pelo Supervisor como invariante, independente do agente de revisão), e o parsing do veredito da revisão.

Fake, atrás de portas e trocável por configuração: os três agentes chamam o `CannedAgentChatClient`, um `IChatClient` determinístico in-process que faz cada papel sem chave. Um `IChatClient` real (Azure OpenAI / OpenAI) entra sem mexer nos agentes. A fonte de precedentes é um catálogo em memória que dá pra trocar por uma fonte via RAG, e o gate da demo aprova sozinho, então troque por um passo de aprovação humana de verdade.

## Testes

20 testes xUnit cobrem a orquestração e o gate em quatro categorias:

- **Desfechos da orquestração** (caminho feliz, rejeição humana, redraft-depois-aprovação, rejeição persistente no limite de tentativas, cancelamento, guarda contra zero tentativas): o supervisor chega ao status terminal correto em todos os cenários.
- **Invariantes de citação** (revisão rejeita rascunho sem citação sem chamar o modelo; supervisor bloqueia rascunho sem citação mesmo quando o agente de revisão aprovaria): a presença da citação é estrutural, não responsabilidade do modelo.
- **Ordem do trace** (golden-trace para o caminho feliz e para o caminho de redraft): a sequência é determinística e as fases são registradas na ordem exata.
- **Adaptadores** (JsonFilePrecedentSource carrega arquivo, respeita o limite top-N, rankeia por relevância e registra corretamente via AddJsonPrecedentSource): o contrato de Ports-and-Adapters é real, não aspiracional.

Os testes substituem o cliente de chat (canned ou um fake apoiado em função) e o gate, então a suíte inteira roda de forma determinística, sem chave e sem rede. Um projeto à parte, `AgenticWorkflow.Maf.Tests`, adiciona testes de aprovação com modelo real, gated por chave, que pulam de forma limpa quando não há chave presente.

## Decisões de arquitetura

As decisões por trás do design estão registradas como ADRs em [`Docs/adr/`](Docs/adr/). Cada uma segue Contexto, Decisão, Consequências, Alternativas, e as condições que nos fariam revisitá-la.

| # | Decisão |
|---|---|
| [0001](Docs/adr/0001-explicit-supervisor-orchestration.md) | Orquestração explícita pelo supervisor em vez de laço guiado pelo modelo |
| [0002](Docs/adr/0002-mandatory-human-gate-no-default.md) | Gate humano obrigatório sem registro default (fail-fast) |
| [0003](Docs/adr/0003-ports-and-keyless-fakes.md) | Ports + fakes determinísticos keyless (build e testes offline) |
| [0004](Docs/adr/0004-citation-propagation.md) | Propagação de citação pela cadeia de agentes |
| [0005](Docs/adr/0005-bounded-redraft-loop.md) | Laço de redação/revisão limitado com desfechos terminais |
| [0006](Docs/adr/0006-precedent-source-port.md) | Fonte de precedentes atrás de uma porta (RAG em produção) |
| [0007](Docs/adr/0007-human-in-the-loop-conformance.md) | Conformidade human-in-the-loop (Res. CNJ 615 + LGPD) |

## Documentação

- [`Docs/architecture.md`](Docs/architecture.md) — componentes, ports, orquestração, desfechos e limitações.
- [`Docs/requirements.md`](Docs/requirements.md) — requisitos funcionais e não-funcionais.
- [`Docs/adr/`](Docs/adr/) — os architecture decision records acima.
- [`Docs/comparacao-gates.md`](Docs/comparacao-gates.md) — o gate estrutural vs. o caminho de aprovação do Microsoft Agent Framework, comparados com sinceridade.

## Escopo e limitações

É um proof-of-concept feito pra mostrar o padrão de orquestração de um agente que produz um entregável de negócio, não um produto jurídico completo. O cliente de chat canned é um substituto determinístico de um LLM, a fonte de precedentes em memória é um substituto léxico do retrieval, e o catálogo de precedentes é pequeno e ilustrativo. A orquestração é explícita de propósito, em vez de guiada pelo modelo. O caminho para produção de cada componente fake é uma troca por configuração atrás das portas que já existem.

## Como construí isto, e o que eu mudaria

Construí este projeto como companion do lexrag-dotnet, para trabalhar uma pergunta diferente: como deixar agentes produzirem um entregável de verdade sem deixá-los emitir sozinhos? A decisão que mais me importa é a menor delas. O container de DI não registra nenhum `IHumanGate` default, então esquecer de plugar um vira uma falha de startup em vez de uma auto-aprovação silenciosa. A garantia mora na ausência de um default, que é mais difícil de desfazer por acidente do que uma flag que alguém precisa marcar.

Mantive a orquestração como código determinístico simples em vez de um laço guiado pelo modelo, porque um workflow jurídico precisa ser reproduzível e revisável passo a passo. Todo agente conversa com um `IChatClient`, então o fake keyless e um modelo Azure real rodam o mesmo caminho de código. Também implementei a primitiva de aprovação do Microsoft Agent Framework num projeto isolado e comparei as duas abordagens com sinceridade, em vez de enfraquecer a que não escolhi.

O que eu mudaria com mais tempo: hoje todo agente compartilha um único `IChatClient`, e DI por chave por papel seria mais limpo; e a revisão garante a presença da citação, não a correção dela, então um modelo real ainda é onde a correção precisaria viver.

## Projeto irmão

Este é um de um par. O [`lexrag-dotnet`](https://github.com/torwi-tech/lexrag-dotnet) é o companion de retrieval: um RAG jurídico com busca híbrida e respostas ancoradas e citadas, e o `IPrecedentSource` natural por trás do passo de pesquisa deste agente. Os dois aplicam a mesma abordagem a dois problemas diferentes (retrieval e orquestração de agentes). O core de domínio não tem dependências externas, todo modelo fica atrás de uma porta com fake determinístico keyless, o fluxo é explícito e auditável em vez de laço guiado pelo modelo, as respostas carregam citações `[Fonte: id]`, e ambos são enquadrados pela Resolução CNJ 615 para IA no Judiciário brasileiro.

## Referências

- Semantic Kernel — orquestração multi-agente (`learn.microsoft.com/semantic-kernel/frameworks/agent/agent-orchestration`): padrões sequential, concurrent, handoff, group-chat e magentic.
- `Microsoft.Extensions.AI` — a abstração `IChatClient` usada aqui, compartilhada pelo Semantic Kernel e pelo Microsoft Agent Framework.
