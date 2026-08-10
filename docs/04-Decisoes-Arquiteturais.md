# Decisões Arquiteturais

> Documento em construção.

## Persistência

Ver [ADR-002](adr/ADR-002-Persistencia.md).

- Banco de dados: SQLite.
- Acesso a dados: Dapper.
- Inicialização do banco por script SQL simples, sem framework de migrations neste momento.
- Registro de lançamentos é independente da consolidação: o caso de uso de registro não conhece o repositório de consolidação.
- A necessidade de reconsolidação de datas retroativas é derivada no momento da consulta, sem materializar esse estado imediatamente no banco. A mecânica exata (comparação de watermark por Id, não mais por timestamp) foi revisada pelo [ADR-006](adr/ADR-006-Decisoes-de-Implementacao-e-Consistencia.md).

## Camada Application

Ver [ADR-003](adr/ADR-003-Camada-Application.md).

- Organização por contexto funcional (Lancamentos, Consolidacoes), com Application Services explícitos (`LancamentoService`, `ConsolidacaoService`) orquestrando os casos de uso.
- Fluxo: Controller → Application Service → Domain / Repository interfaces → Infrastructure.
- `ILancamentoRepository` e `IConsolidacaoRepository` pertencem à camada Application (`Abstractions/Persistence`), não ao Domain (revisado pelo [ADR-006](adr/ADR-006-Decisoes-de-Implementacao-e-Consistencia.md)).
- Controllers não contêm regras de negócio; a regra de cálculo do saldo pertence ao Domain.
- MediatR e CQRS formal não serão utilizados.
- Não será adicionada biblioteca de mapeamento; mapeamentos entre Requests, entidades e Responses são explícitos.
- Não será adicionada biblioteca externa de validação enquanto os recursos da plataforma forem suficientes.

## Contratos HTTP

Ver [ADR-004](adr/ADR-004-Contratos-HTTP.md).

- API baseada em Controllers, organizada nos contextos Lancamentos e Consolidacoes, sem CRUD completo por convenção.
- Endpoints previstos: `POST /api/lancamentos`, `GET /api/lancamentos/{id}`, `GET /api/lancamentos?data={data}`, `GET /api/consolidacoes/pendentes`, `POST /api/consolidacoes/{data}`, `GET /api/consolidacoes/{data}`.
- Lançamentos com data futura não são permitidos; `POST /api/consolidacoes/{data}` para D0, data futura ou data sem lançamentos resulta em `400 Bad Request` (somente datas até D-1 com lançamentos são elegíveis).
- `GET /api/consolidacoes/{data}` sem consolidação persistida retorna `404 Not Found` mesmo quando a data é D0 ou futura — GET nunca retorna `400` só pela data; `400` é exclusivo do `POST`.
- `GET /api/lancamentos` sem o parâmetro `data` retorna `400 Bad Request` — `data` é obrigatório, não existe listagem irrestrita.
- `ConsolidacaoDiaria` representa `TotalCreditos`, `TotalDebitos`, `Saldo`, `UltimoLancamentoIdConsolidado` e `ConsolidadoEm` — sem campo `Status` (removido pelo [ADR-006](adr/ADR-006-Decisoes-de-Implementacao-e-Consistencia.md)).
- Datas de negócio (`Data`) utilizam `DateOnly`; informações de rastreabilidade temporal (`CriadoEm`, `ConsolidadoEm`) utilizam `DateTimeOffset` em UTC.
- Entidades de Domain não são expostas diretamente como contratos HTTP; erros utilizam `ProblemDetails`; enums são representados por string nos contratos JSON.

## Estratégia de Testes

Ver [ADR-005](adr/ADR-005-Estrategia-de-Testes.md).

- Projeto único `FluxoCaixa.Tests`, organizado em Domain, Application, Integration (`Api` e `Persistence`) e Performance — sem projeto separado para Infrastructure.
- xUnit, sem Moq inicialmente (Fakes simples) e sem FluentAssertions.
- Testes de contrato HTTP em `Integration/Api` via `WebApplicationFactory`; testes de SQLite/Dapper reais (upsert, watermark, concorrência, precisão monetária, consistência de leitura) em `Integration/Persistence`.
- Teste dedicado à reconsolidação retroativa por watermark de Id (ADR-006) como documentação executável.
- Teste de desempenho/concorrência separado, evidenciando o cenário de ~50 req/s com até 5% de perda tolerada, sem se apresentar como benchmark de capacidade produtiva.
- A proteção contra concorrência na consolidação de uma mesma data (Data como chave natural, upsert atômico, watermark não regressivo) é decisão fechada e obrigatória, independente do resultado de qualquer teste; os testes comprovam o comportamento, não decidem se ele existe.

## Decisões de Implementação e Consistência

Ver [ADR-006](adr/ADR-006-Decisoes-de-Implementacao-e-Consistencia.md).

- `Lancamento.Id` é `long`, gerado pelo SQLite (`INTEGER PRIMARY KEY`), sem `Guid`. `ConsolidacaoDiaria` não possui Id artificial — Data é a chave natural.
- Valores monetários em `decimal` no Domain/Application/contratos HTTP; persistidos como centavos (`INTEGER`) no SQLite, com conversão isolada na Infrastructure; valores com mais de duas casas decimais são rejeitados — validação é invariante do próprio `Lancamento`, não do Controller.
- `TimeProvider` pertence à Application, não é injetado no Domain: a Application consulta o relógio e passa valores explícitos (`DateOnly`/`DateTimeOffset`) ao Domain. Datas de negócio (Hoje, D0, D-1, data futura) usam data local; timestamps de rastreabilidade usam UTC. Sem `DateTime.Now`/`DateTime.UtcNow` espalhado pelo código.
- Acesso a dados via Dapper + `Microsoft.Data.Sqlite`. Configurações específicas de concorrência do SQLite (WAL, `busy_timeout`, PRAGMAs) não são fechadas antecipadamente, apenas a regra arquitetural de consistência sob concorrência.
- `StatusConsolidacao` foi eliminado por completo do modelo. Uma `ConsolidacaoDiaria` persistida representa exclusivamente sucesso; falhas não são persistidas, apenas registradas via `ILogger<T>`, preservando o último consolidado válido.
- "Pendente" nunca foi e continua não sendo estado persistido; a condição de pendência é derivada comparando o Id dos lançamentos com `UltimoLancamentoIdConsolidado` (watermark), não mais por comparação de timestamps (`CriadoEm`/`AtualizadoEm`) — estratégia revogada por race condition. Esta decisão substitui qualquer documentação anterior que tratasse Pendente/Erro como valor persistido ou a reconsolidação como baseada em timestamp.
- Cada consolidação diária é independente das demais: sem `SaldoAnterior`, `SaldoInicial` ou `SaldoAcumulado`.
- Persistência da consolidação por upsert atômico por Data, respeitando `novo.UltimoLancamentoIdConsolidado >= atual.UltimoLancamentoIdConsolidado` para impedir que uma consolidação obsoleta sobrescreva uma mais recente, evitando o padrão SELECT → decisão → INSERT/UPDATE.
- `ILancamentoRepository` e `IConsolidacaoRepository` pertencem à camada Application, não ao Domain.
- Operações de I/O usam `async`/`await` com `CancellationToken` propagado.
- Observabilidade via `ILogger<T>` nativo, sem Serilog/OpenTelemetry neste momento.