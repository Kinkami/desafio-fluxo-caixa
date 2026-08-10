# Convenções

## Idioma

- Conceitos de negócio são escritos em português.
- Termos técnicos e arquiteturais consolidados no ecossistema .NET permanecem em inglês.

Ver [ADR-001](adr/ADR-001-Convencao-de-Idioma-e-Nomenclatura.md).

### Exemplos de negócio

- Lancamento
- ConsolidacaoDiaria
- TipoLancamento
- Valor
- Saldo
- Data

### Exemplos técnicos

- Api
- Application
- Domain
- Infrastructure
- Controller
- Repository
- DTO
- Entity
- Enum
- Exception

## Solution prevista

- FluxoCaixa.sln

## Projetos previstos

- FluxoCaixa.Api
- FluxoCaixa.Application
- FluxoCaixa.Domain
- FluxoCaixa.Infrastructure
- FluxoCaixa.Tests

## API

- Será utilizada abordagem baseada em Controllers.
- Minimal API não será utilizada nesta versão.

## Classes e records

- Entidades de domínio serão classes.
- DTOs, requests e responses poderão utilizar records quando representarem dados sem identidade e preferencialmente imutáveis.
- A decisão deve considerar semântica, e não apenas preferência de sintaxe.

## Tipos de data e tempo

Ver [ADR-004](adr/ADR-004-Contratos-HTTP.md) e [ADR-006](adr/ADR-006-Decisoes-de-Implementacao-e-Consistencia.md).

- Data de negócio: utilizar `DateOnly` quando o conceito representar somente uma data de calendário (ex.: `Lancamento.Data`, `ConsolidacaoDiaria.Data`).
- Informações de rastreabilidade temporal: utilizar `DateTimeOffset` em UTC (ex.: `Lancamento.CriadoEm`, `ConsolidacaoDiaria.ConsolidadoEm`).
- Regras dependentes da data/hora atual devem obter a referência temporal via `TimeProvider`, em vez de acessar diretamente `DateTime.Now`/`DateTime.UtcNow`. `TimeProvider` pertence à camada Application — a Application consulta o relógio e passa valores explícitos (`DateOnly`/`DateTimeOffset`) ao Domain; entidades do Domain não recebem `TimeProvider` injetado.

## Identificadores

Ver [ADR-006](adr/ADR-006-Decisoes-de-Implementacao-e-Consistencia.md).

- Identificadores de entidades persistidas com identidade própria utilizam `long`, gerados pelo SQLite (`INTEGER PRIMARY KEY`) — caso de `Lancamento.Id`.
- `ConsolidacaoDiaria` não possui Id artificial; sua chave natural é `Data`.
- `Guid` não será utilizado neste momento.

## Valores monetários

Ver [ADR-006](adr/ADR-006-Decisoes-de-Implementacao-e-Consistencia.md).

- No Domain, Application e contratos HTTP, valores monetários utilizam `decimal`.
- Na persistência SQLite, valores monetários são armazenados em centavos como `INTEGER`; a conversão é responsabilidade exclusiva da Infrastructure e não deve vazar para o Domain.
- A regra de no máximo duas casas decimais é invariante do Domain (`Lancamento` rejeita a criação de estado inválido), não uma validação de Controller ou de formato do payload HTTP.

## Acesso a dados

Ver [ADR-006](adr/ADR-006-Decisoes-de-Implementacao-e-Consistencia.md).

- SQLite acessado via Dapper + `Microsoft.Data.Sqlite`. Não utilizar `System.Data.SQLite` ou outro provider alternativo.
- Configurações específicas de concorrência do SQLite (WAL, `busy_timeout`, PRAGMAs) não são fechadas antecipadamente; poderão ser ajustadas durante a implementação de forma proporcional ao comportamento observado nos testes.