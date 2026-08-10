# Arquitetura

> Documento em construção.

## Persistência

- Banco de dados: SQLite (arquivo, sem servidor externo).
- Acesso a dados: Dapper.
- Criação inicial da estrutura por script SQL simples; sem framework de migrations neste momento.
- Tabela `Lancamentos`: Id, Data, Valor, Tipo, CriadoEm.
- Tabela `ConsolidacoesDiarias`: Data (chave natural, sem Id artificial), TotalCreditos, TotalDebitos, Saldo, UltimoLancamentoIdConsolidado, ConsolidadoEm, com restrição de unicidade em Data.

## Princípio arquitetural: independência entre lançamentos e consolidação

A persistência de um lançamento deve ser independente da consolidação. Falhas, indisponibilidade ou necessidade de reprocessamento da consolidação não devem impedir o registro de novos lançamentos.

O caso de uso de registro de lançamento persiste o lançamento e encerra sua responsabilidade, sem depender do serviço ou repositório de consolidação. A necessidade de reconsolidação é detectada pelo fluxo responsável pela consulta das datas que necessitam consolidação, comparando o Id dos lançamentos com o watermark `UltimoLancamentoIdConsolidado` da consolidação existente (ver [ADR-006](adr/ADR-006-Decisoes-de-Implementacao-e-Consistencia.md)).

Ver [ADR-002](adr/ADR-002-Persistencia.md).

## Camada Application

A camada Application é organizada por contexto funcional, utilizando Application Services explícitos para representar e orquestrar os casos de uso:

- `Lancamentos`: `LancamentoService`, `CriarLancamentoRequest`, `LancamentoResponse`.
- `Consolidacoes`: `ConsolidacaoService`, `ConsolidarDiaRequest`, `ConsolidacaoResponse`.

Fluxo conceitual:

```
Controller
    ↓
Application Service
    ↓
Domain / Repository interfaces
    ↓
Infrastructure
```

Controllers cuidam apenas das preocupações HTTP e não contêm regras de negócio. A Application orquestra casos de uso e não conhece detalhes de persistência. O Domain não depende de Application, Infrastructure ou Api — e não conhece Repository, banco, Dapper ou SQLite. `ILancamentoRepository` e `IConsolidacaoRepository` pertencem à camada Application (`FluxoCaixa.Application/Abstractions/Persistence`), não ao Domain (ver [ADR-006](adr/ADR-006-Decisoes-de-Implementacao-e-Consistencia.md)). A Infrastructure implementa essas interfaces de persistência.

A regra de cálculo do saldo (créditos menos débitos) é uma regra de domínio, sem Domain Service exclusivo enquanto a complexidade não justificar essa abstração.

MediatR, CQRS formal e bibliotecas de mapeamento não serão utilizados neste momento.

Ver [ADR-003](adr/ADR-003-Camada-Application.md).

## Contratos HTTP

A API utiliza Controllers, organizados nos contextos Lancamentos e Consolidacoes, sem CRUD completo por convenção — somente endpoints com utilidade concreta são expostos:

- `POST /api/lancamentos`
- `GET /api/lancamentos/{id}`
- `GET /api/lancamentos?data={data}`
- `GET /api/consolidacoes/pendentes`
- `POST /api/consolidacoes/{data}`
- `GET /api/consolidacoes/{data}`

Regras de contrato relevantes:

- Lançamentos com data futura não são permitidos (data deve ser `<=` data atual).
- Consolidação não é permitida para D0, data futura ou data sem lançamentos; tentativa nesses casos resulta em `400 Bad Request`. Apenas datas até D-1 com lançamentos são elegíveis (`GET /api/consolidacoes/pendentes` segue essa regra).
- Enums nos contratos JSON são representados por string (ex.: `"tipo": "Credito"`).
- `ConsolidacaoDiaria` representa `TotalCreditos`, `TotalDebitos`, `Saldo`, `UltimoLancamentoIdConsolidado` e `ConsolidadoEm` (sem `Status`, removido pelo ADR-006).
- Datas de negócio (`Data`) utilizam `DateOnly`; timestamps de rastreabilidade (`CriadoEm`, `ConsolidadoEm`) utilizam `DateTimeOffset` em UTC.
- Entidades de Domain não são expostas diretamente pelos Controllers; erros utilizam `ProblemDetails`.
- `GET /api/lancamentos` exige o parâmetro `data`; sem ele, `400 Bad Request`.
- `GET /api/consolidacoes/{data}` retorna `404 Not Found` sempre que não existir consolidação persistida para a data — inclusive quando a data é D0 ou futura. `400 Bad Request` é exclusivo da tentativa de execução via `POST /api/consolidacoes/{data}` (ver [ADR-006](adr/ADR-006-Decisoes-de-Implementacao-e-Consistencia.md)).

Ver [ADR-004](adr/ADR-004-Contratos-HTTP.md).

## Estratégia de testes

Um único projeto `FluxoCaixa.Tests`, organizado em Domain, Application, Integration (`Api` e `Persistence`) e Performance:

- Domain e Application: testes rápidos, isolados, sem banco de dados ou HTTP; framework xUnit, sem Moq nem FluentAssertions.
- Integration/Api: `WebApplicationFactory` com instância isolada de SQLite, validando o fluxo HTTP → Controller → Application → Domain → Repository → Dapper → SQLite (contratos HTTP).
- Integration/Persistence: SQLite real de teste, validando upsert atômico, watermark não regressivo, concorrência entre consolidações da mesma data, leitura consistente de totais + watermark e conversão decimal ↔ centavos. Não existe projeto separado para Infrastructure — esses testes vivem aqui.
- Performance: teste separado, dedicado ao cenário de pico de ~50 requisições por segundo definido nos requisitos; não substitui Integration/Persistence.

Os testes funcionam também como documentação executável das decisões registradas nos ADRs, incluindo a independência entre lançamentos e consolidação e a estratégia de reconsolidação retroativa.

Ver [ADR-005](adr/ADR-005-Estrategia-de-Testes.md).

## Decisões de implementação e consistência

- Identificadores: `Lancamento.Id` é `long`, gerado pelo SQLite (`INTEGER PRIMARY KEY`); não será utilizado `Guid`. `ConsolidacaoDiaria` não possui Id artificial — sua chave natural é `Data`.
- Valores monetários: `decimal` no Domain/Application/contratos HTTP; persistidos em centavos como `INTEGER` no SQLite, com a conversão sob responsabilidade da Infrastructure. Valores com mais de duas casas decimais são rejeitados, não arredondados — **essa validação é invariante do Domain** (`Lancamento` impede a criação do estado inválido), não uma checagem de Controller ou regex sobre o payload HTTP.
- Data e relógio: `TimeProvider` pertence à **Application**, não é injetado em entidades do Domain. A Application consulta o `TimeProvider`, obtém Hoje/Agora e repassa valores explícitos (`DateOnly`, `DateTimeOffset`) ao Domain. Datas de negócio (Hoje, D0, D-1, data futura) usam a data local; timestamps de rastreabilidade usam UTC. Não espalhar `DateTime.Now`/`DateTime.UtcNow` diretamente pelo código.
- Acesso a dados: Dapper + `Microsoft.Data.Sqlite` (não `System.Data.SQLite` nem outro provider). Configurações específicas de concorrência do SQLite (WAL, `busy_timeout`, retry, PRAGMAs) não são fechadas antecipadamente — poderão ser ajustadas durante a implementação de forma proporcional ao comportamento observado nos testes.
- `StatusConsolidacao` foi eliminado do modelo. Uma `ConsolidacaoDiaria` persistida representa somente uma consolidação concluída com sucesso; falhas não são persistidas (apenas registradas via `ILogger<T>`) e preservam o último consolidado válido existente.
- A pendência (necessidade de consolidação) é derivada por comparação de watermark: uma data necessita consolidação quando não possui `ConsolidacaoDiaria` ou quando existe lançamento daquela data com Id maior que `UltimoLancamentoIdConsolidado`. Não são utilizados timestamps (`CriadoEm`/`AtualizadoEm`) para essa comparação — estratégia revogada por race condition.
- Cada consolidação diária é independente: o cálculo de `Saldo = TotalCreditos - TotalDebitos` considera somente os lançamentos da própria data, sem saldo acumulado entre dias.
- Concorrência na consolidação: persistência por upsert atômico por Data em `ConsolidacoesDiarias`, respeitando `novo.UltimoLancamentoIdConsolidado >= atual.UltimoLancamentoIdConsolidado` para impedir que uma consolidação obsoleta sobrescreva uma mais recente; evita o padrão SELECT → decisão → INSERT/UPDATE; sem lock distribuído ou infraestrutura externa.
- `ILancamentoRepository` e `IConsolidacaoRepository` pertencem à camada Application, não ao Domain.
- Operações de I/O utilizam `async`/`await` com propagação de `CancellationToken` em Controllers, Application Services e Repositories.
- Observabilidade: `ILogger<T>` nativo do .NET, sem Serilog/OpenTelemetry neste momento.

Ver [ADR-006](adr/ADR-006-Decisoes-de-Implementacao-e-Consistencia.md).