# AI Context

Este documento resume o estado atual das decisões do projeto FluxoCaixa para orientar assistentes de IA na implementação. Ele não substitui os ADRs — em caso de dúvida ou detalhe adicional, consulte `docs/adr/`. Este resumo reflete o estado após a revisão final de consistência anterior à primeira implementação.

## Visão geral

Aplicação C# para registro de lançamentos financeiros (crédito/débito) e consolidação diária de saldo. Prioriza simplicidade, testabilidade e baixo acoplamento, evitando tecnologias e abstrações sem necessidade concreta (ver `docs/00-Visao-do-Projeto.md`).

## Modelo de domínio (fonte de verdade: ADR-006)

```
Lancamento
- Id: long (INTEGER PRIMARY KEY, gerado pelo SQLite)
- Data: DateOnly
- Valor: decimal
- Tipo: TipoLancamento (Credito | Debito)
- CriadoEm: DateTimeOffset (UTC)
```

- Append-only: sem alteração ou exclusão de lançamentos.

```
ConsolidacaoDiaria
- Data: DateOnly (chave natural, SEM Id artificial)
- TotalCreditos: decimal
- TotalDebitos: decimal
- Saldo: decimal (= TotalCreditos - TotalDebitos, só da própria data)
- UltimoLancamentoIdConsolidado: long
- ConsolidadoEm: DateTimeOffset (UTC)
```

- **Não existe `StatusConsolidacao`.** Uma `ConsolidacaoDiaria` persistida representa sempre e somente sucesso. Se a consolidação falhar, nada é persistido; a falha é só registrada via `ILogger<T>`, preservando o último consolidado válido.
- Pendência (necessidade de consolidação) é **sempre derivada**, nunca um campo persistido: uma data precisa consolidação quando tem lançamentos, é anterior a hoje, e (não existe consolidação OU existe lançamento com Id > `UltimoLancamentoIdConsolidado`).
- **Não usar comparação de timestamps** (`CriadoEm` vs algum "AtualizadoEm") para decidir pendência — essa estratégia foi revogada por race condition. Use sempre o watermark de Id.
- Consolidações de datas diferentes são totalmente independentes: sem `SaldoAnterior`/`SaldoAcumulado`.
- **`Valor` com mais de duas casas decimais é rejeitado por `Lancamento` mesmo (invariante de Domain)** — nunca uma checagem de Controller/regex sobre o JSON. Nunca arredondar silenciosamente.
- **`TimeProvider` não é injetado no Domain.** A Application consulta o `TimeProvider`, obtém a data local (Hoje) e passa um `DateOnly`/`DateTimeOffset` explícito para o Domain. `Lancamento`/`ConsolidacaoDiaria` só recebem tipos simples, nunca `TimeProvider`.

## Camadas e dependências

```
Domain ← Application ← Infrastructure / Api
```

- `FluxoCaixa.Domain`: `Entities` (`Lancamento`, `ConsolidacaoDiaria`) e `Enums` (`TipoLancamento`). Não conhece Repository, banco, Dapper, SQLite, Application, Infrastructure ou Api.
- `FluxoCaixa.Application`: Application Services explícitos (`LancamentoService`, `ConsolidacaoService`), organizados por contexto (`Lancamentos`, `Consolidacoes`). As interfaces `ILancamentoRepository`/`IConsolidacaoRepository` ficam aqui, em `Abstractions/Persistence` — **não no Domain**.
- `FluxoCaixa.Infrastructure`: implementa as interfaces de persistência com Dapper/SQLite.
- `FluxoCaixa.Api`: Controllers, tradução HTTP ↔ contratos da Application. Sem regra de negócio.

Não usar: MediatR, CQRS formal, AutoMapper, Repository genérico, `ILancamentoService`/`IConsolidacaoService` (sem necessidade concreta), Domain Events, mensageria/filas, lock distribuído/Redis.

## Persistência

- SQLite + Dapper + `Microsoft.Data.Sqlite` (não `System.Data.SQLite`). Script SQL simples para criar o schema, sem migrations.
- `Lancamentos`: Id, Data, Valor (centavos, INTEGER), Tipo, CriadoEm.
- `ConsolidacoesDiarias`: Data (chave única/natural), TotalCreditos, TotalDebitos, Saldo (todos em centavos, INTEGER), UltimoLancamentoIdConsolidado, ConsolidadoEm.
- Valores monetários: `decimal` no Domain/Application/HTTP; centavos (`INTEGER`) só na Infrastructure. Entrada com mais de 2 casas decimais é **rejeitada pelo Domain**, nunca arredondada, nunca validada só no Controller.
- Upsert de consolidação deve ser atômico e respeitar `novo.UltimoLancamentoIdConsolidado >= atual.UltimoLancamentoIdConsolidado` — uma consolidação concorrente mais antiga não pode sobrescrever uma mais nova. **Essa proteção é obrigatória e incondicional**, não depende do resultado de nenhum teste de desempenho.
- WAL, `busy_timeout`, retry customizado e outros PRAGMAs do SQLite não estão fechados — ajustar de forma proporcional caso os testes evidenciem necessidade.

## Contratos HTTP

- `POST /api/lancamentos` → 201, aponta para `GET /api/lancamentos/{id}`.
- `GET /api/lancamentos/{id}` → 200 ou 404.
- `GET /api/lancamentos?data={data}` → 200. **`data` é obrigatório**: sem ele, `GET /api/lancamentos` → 400. Não existe listagem irrestrita.
- `GET /api/consolidacoes/pendentes` → 200.
- `POST /api/consolidacoes/{data}` → 200; **400** se D0, data futura ou sem lançamentos.
- `GET /api/consolidacoes/{data}` → 200, ou **404** se não existe consolidação persistida — **inclusive quando a data é D0 ou futura**. GET nunca retorna 400 só pela data; 400 é exclusivo do POST.
- Resposta de consolidação **não tem campo `status`**. `UltimoLancamentoIdConsolidado` é interno por padrão, não exposto automaticamente.
- Enums em JSON são string (`"tipo": "Credito"`), não número.
- Erros usam `ProblemDetails`.

## Tempo e concorrência

- `TimeProvider` pertence à **Application**, nunca é injetado em entidades do Domain. A Application consulta o relógio e passa `DateOnly`/`DateTimeOffset` explícitos ao Domain. Nunca `DateTime.Now`/`DateTime.UtcNow` direto em nenhuma camada.
- `async`/`await` com `CancellationToken` em Controllers, Application Services e Repositories.
- Observabilidade só com `ILogger<T>` nativo (sem Serilog/OpenTelemetry).

## Testes

Ver ADR-005 e ADR-006. Projeto único `FluxoCaixa.Tests` (Domain, Application, Integration/`Api`, Integration/`Persistence`, Performance) — sem projeto separado para Infrastructure. Testes de SQLite/Dapper reais (upsert, watermark não regressivo, concorrência, precisão monetária, consistência de leitura, preservação do consolidado válido em falha) ficam em `Integration/Persistence`, com SQLite real de teste. Testes de contrato HTTP ficam em `Integration/Api`. xUnit sem Moq/FluentAssertions; Fakes só para Application. Testes devem cobrir especificamente: pendência por watermark, reconsolidação retroativa, concorrência entre consolidações (watermark não regressivo), consolidação falha preserva consolidado anterior, precisão monetária (incluindo rejeição de valor com >2 casas decimais no Domain), independência entre dias, D0/data futura não elegíveis para POST, GET de D0/futuro sem consolidação retornando 404, GET de lançamentos sem `data` retornando 400, e o cenário de ~50 req/s.

## Índice de ADRs

- ADR-001: convenção de idioma e nomenclatura.
- ADR-002: persistência (SQLite/Dapper) — parcialmente revisado pelo ADR-006 (watermark substitui timestamp).
- ADR-003: camada Application — parcialmente revisado pelo ADR-006 (localização das repository interfaces).
- ADR-004: contratos HTTP — parcialmente revisado pelo ADR-006 (resposta de consolidação sem status).
- ADR-005: estratégia de testes — parcialmente revisado pelo ADR-006 (testes de watermark substituem testes de status/timestamp).
- ADR-006: decisões finais de implementação e consistência — **fonte de verdade** para os pontos acima.
