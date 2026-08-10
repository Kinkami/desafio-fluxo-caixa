# Engineering Guide

Guia prático de engenharia para a implementação do FluxoCaixa. Complementa `ai/AI_CONTEXT.md` (resumo de decisões) e `docs/adr/` (justificativas completas).

## Princípios a seguir

- Não adicionar tecnologia, padrão ou abstração sem necessidade concreta (ver `docs/00-Visao-do-Projeto.md`).
- Preferir código explícito e fácil de navegar a abstrações antecipadas.
- Domain nunca depende de Application, Infrastructure ou Api, nem conhece Repository/Dapper/SQLite.
- Cada decisão de implementação deve ser proporcional ao tamanho do desafio — evitar infraestrutura distribuída, mensageria ou coordenação externa.

## Estrutura física prevista

```
FluxoCaixa.sln

src/
├── FluxoCaixa.Api
├── FluxoCaixa.Application
├── FluxoCaixa.Domain
└── FluxoCaixa.Infrastructure

tests/
└── FluxoCaixa.Tests

docs/
ai/
```

## Checklist ao implementar Lancamento

- `Id: long`, `Data: DateOnly`, `Valor: decimal`, `Tipo: TipoLancamento`, `CriadoEm: DateTimeOffset` (UTC).
- Validar dentro do próprio `Lancamento` (invariante de Domain, não do Controller): Valor > 0, Valor com no máximo 2 casas decimais (rejeitar, nunca arredondar), Data <= hoje.
- `Lancamento` recebe `DateOnly hoje` como parâmetro explícito — não recebe `TimeProvider`. Quem consulta o `TimeProvider` e calcula "hoje" é a Application.
- Sem update/delete.
- Registro de lançamento não deve depender de `IConsolidacaoRepository` — o caso de uso encerra ao persistir o lançamento.

## Checklist ao implementar ConsolidacaoDiaria

- `Data: DateOnly` (chave natural, sem Id), `TotalCreditos`, `TotalDebitos`, `Saldo: decimal`, `UltimoLancamentoIdConsolidado: long`, `ConsolidadoEm: DateTimeOffset` (UTC).
- Sem `StatusConsolidacao` — não criar esse enum.
- Cálculo considera somente lançamentos da própria data (sem saldo de dia anterior).
- Leitura de créditos, débitos e maior Id deve vir de um conjunto consistente de lançamentos (mesma consulta/transação), para não misturar dados de momentos diferentes sob concorrência.
- Se a consolidação falhar, não persistir nada; logar via `ILogger<T>` e devolver erro adequado.
- Persistir via upsert atômico por Data, condicionado a `novo.UltimoLancamentoIdConsolidado >= atual.UltimoLancamentoIdConsolidado`.

## Checklist de pendência de consolidação

Uma data precisa consolidação quando: possui lançamentos E é anterior a hoje E (não existe `ConsolidacaoDiaria` para a data OU existe lançamento da data com `Id > UltimoLancamentoIdConsolidado`).

Nunca usar `CriadoEm > algumTimestampDaConsolidacao` para essa decisão.

## Checklist de camadas

- Interfaces de repositório (`ILancamentoRepository`, `IConsolidacaoRepository`) vivem em `FluxoCaixa.Application/Abstractions/Persistence`.
- Application Services (`LancamentoService`, `ConsolidacaoService`) são usados diretamente via DI — sem interface própria enquanto houver uma única implementação.
- Controllers só fazem: bind HTTP, chamar Application Service, montar resposta HTTP. Sem regra de negócio.
- Sem MediatR, CQRS formal, AutoMapper.

## Checklist de contratos HTTP

- Enums em JSON como string.
- `POST /api/lancamentos` → 201 + Location para `GET /api/lancamentos/{id}`.
- `GET /api/lancamentos` sem `data` → 400 (parâmetro obrigatório).
- `POST /api/consolidacoes/{data}` → 400 se D0, data futura, ou data sem lançamentos.
- `GET /api/consolidacoes/{data}` sem consolidação persistida → 404, mesmo se a data for D0 ou futura. Nunca 400 num GET só por causa da data.
- Resposta de consolidação sem campo `status`; `UltimoLancamentoIdConsolidado` não exposto por padrão.
- Erros via `ProblemDetails`.

## Checklist de dinheiro

- `decimal` em Domain/Application/HTTP.
- Centavos (`INTEGER`) só na Infrastructure, na conversão de/para persistência.
- Entrada com mais de 2 casas decimais é rejeitada dentro do `Lancamento` (Domain), nunca arredondada, nunca validada só via regex/Controller.

## Checklist de concorrência e SQLite

- Provider: Dapper + `Microsoft.Data.Sqlite`.
- Upsert de `ConsolidacaoDiaria` atômico por Data, condicionado a `novo.UltimoLancamentoIdConsolidado >= atual.UltimoLancamentoIdConsolidado`. Isso é obrigatório desde já — não depende do resultado do teste de desempenho.
- WAL, `busy_timeout`, retry customizado, PRAGMAs adicionais: não pré-configurar; ajustar só se os testes reais evidenciarem necessidade.

## Checklist de testes

- xUnit; Fakes em vez de Moq; assertions nativas em vez de FluentAssertions.
- Estrutura: `Domain`, `Application`, `Integration/Api` (contratos HTTP via `WebApplicationFactory`), `Integration/Persistence` (SQLite real: upsert, watermark, concorrência, precisão monetária, leitura consistente), `Performance` (~50 req/s). Sem projeto separado para Infrastructure.
- Cobrir cada premissa do ADR-005/ADR-006 (lista detalhada em `docs/adr/ADR-006-Decisoes-de-Implementacao-e-Consistencia.md`, seção "Testes afetados").
- Teste de desempenho (~50 req/s) isolado dos testes funcionais, tratado como evidência reproduzível local, não benchmark.

## Ao implementar, sempre checar primeiro

1. `docs/adr/ADR-006-Decisoes-de-Implementacao-e-Consistencia.md` — decisões finais e mais recentes.
2. `ai/AI_CONTEXT.md` — resumo rápido.
3. ADRs 002–005 apenas para contexto/motivação histórica; onde conflitarem com o ADR-006, o ADR-006 prevalece.
