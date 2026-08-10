# Fluxo de Caixa

Aplicação para registro de lançamentos financeiros (crédito/débito) e consolidação diária de saldo, desenvolvida como desafio técnico em C#/.NET.

## Sobre o desafio

O desafio pede uma aplicação capaz de:

- registrar lançamentos financeiros de crédito e débito;
- consolidar diariamente o saldo (créditos − débitos) de cada data;
- manter o registro de lançamentos funcionando mesmo que a consolidação esteja indisponível ou falhando;
- suportar um cenário de pico de aproximadamente 50 chamadas por segundo no serviço de consolidação, admitindo perda máxima de 5% das requisições;
- ser entregue com testes automatizados e boas práticas de engenharia (Clean Code, SOLID, separação de responsabilidades).

O detalhamento completo dos requisitos e das premissas assumidas está em [`docs/01-Requisitos.md`](docs/01-Requisitos.md).

## Objetivo da solução

A solução prioriza **simplicidade, clareza, baixo acoplamento, testabilidade e consistência**, evitando infraestrutura e abstrações sem necessidade concreta. O objetivo não foi demonstrar o maior número possível de patterns, e sim justificar cada decisão técnica pelo problema que ela resolve. As decisões e seus motivos estão registrados em [`docs/`](docs/) e [`docs/adr/`](docs/adr/), que continuam sendo a fonte de verdade do projeto.

## Stack

- **.NET 10** (SDK fixado em `global.json`)
- **ASP.NET Core** com Controllers (sem Minimal API)
- **Dapper** para acesso a dados
- **Microsoft.Data.Sqlite** como provider
- **SQLite** como banco de dados (arquivo local)
- **xUnit** para testes
- **WebApplicationFactory** para testes de integração HTTP

Nenhum ORM (Entity Framework), mensageria, cache distribuído ou ferramenta externa de carga foi utilizado.

## Arquitetura

Quatro projetos em `src/`, com dependências em uma única direção, e um projeto de testes:

```
Domain            → sem dependências de outros projetos
Application       → Domain
Infrastructure    → Application + Domain
Api               → Application + Infrastructure
Tests             → projetos necessários aos testes
```

```
FluxoCaixa.Domain           FluxoCaixa.Application        FluxoCaixa.Infrastructure     FluxoCaixa.Api
─────────────────           ──────────────────────        ──────────────────────────     ──────────────
Entidades                   Application Services           Implementação dos              Controllers
Invariantes                 Casos de uso                   repositories (Dapper)          Binding HTTP
Regras de negócio           Abstrações de Repository        SQL + conversões monetárias    ProblemDetails
                             TimeProvider                    Script de inicialização        DI / composição
Sem dependências externas   Depende só de Domain            Depende de Application/Domain  Depende de Application/Infrastructure
```

- **Domain**: entidades (`Lancamento`, `ConsolidacaoDiaria`) e suas invariantes. Não conhece Repository, Dapper, SQLite ou `TimeProvider`.
- **Application**: Application Services (`LancamentoService`, `ConsolidacaoService`) que orquestram os casos de uso; define as interfaces de repositório (`ILancamentoRepository`, `IConsolidacaoRepository`) que a Infrastructure implementa; usa `TimeProvider` para qualquer regra dependente de data/hora atual.
- **Infrastructure**: implementação dos repositories com Dapper contra SQLite, conversão entre `decimal` e centavos, e o script SQL de inicialização do schema.
- **Api**: Controllers finos, tradução HTTP ↔ contratos da Application, tratamento de erros via `ProblemDetails` e composição de dependências (`Program.cs`).

Essa separação segue o espírito de uma arquitetura em camadas com inversão de dependência (a Infrastructure depende da Application, não o contrário) — sem se apoiar em nenhuma denominação formal específica não definida na documentação do projeto.

### Estrutura de pastas

```
src/
├── FluxoCaixa.Api             # Controllers, Program.cs, tratamento de erros
├── FluxoCaixa.Application     # Application Services, DTOs, abstrações de Repository
├── FluxoCaixa.Domain          # Entidades e regras de negócio
└── FluxoCaixa.Infrastructure  # Dapper, SQLite, script de schema

tests/
└── FluxoCaixa.Tests
    ├── Domain
    ├── Application
    ├── Integration          # testes HTTP (WebApplicationFactory)
    │   └── Persistence      # testes contra SQLite real, sem HTTP
    └── Performance
        └── Diagnostics      # testes diagnósticos, não validam o requisito

docs/       # visão, requisitos, arquitetura, convenções, backlog, trade-offs
docs/adr/   # Architecture Decision Records
ai/         # contexto e guia de engenharia para assistentes de IA
```

## Modelo de domínio

**Lancamento**

| Campo | Tipo |
|---|---|
| `Id` | `long` |
| `Data` | `DateOnly` |
| `Valor` | `decimal` |
| `Tipo` | `TipoLancamento` (`Credito` \| `Debito`) |
| `CriadoEm` | `DateTimeOffset` (UTC) |

**ConsolidacaoDiaria** (sua identidade natural é a própria `Data`; não existe Id artificial)

| Campo | Tipo |
|---|---|
| `Data` | `DateOnly` |
| `TotalCreditos` | `decimal` |
| `TotalDebitos` | `decimal` |
| `Saldo` | `decimal` |
| `UltimoLancamentoIdConsolidado` | `long` |
| `ConsolidadoEm` | `DateTimeOffset` (UTC) |

O saldo é sempre `Saldo = TotalCreditos - TotalDebitos` **daquele dia**. Não existe saldo acumulado nem qualquer dependência entre a consolidação de uma data e a de outra — cada dia é consolidado de forma completamente independente.

## Dinheiro

- `decimal` em Domain, Application e contratos HTTP.
- `INTEGER` (centavos) apenas dentro da Infrastructure, na tabela SQLite — a conversão nunca vaza para as demais camadas.
- Valores aceitos possuem no máximo duas casas decimais; entradas com mais casas são **rejeitadas**, nunca arredondadas silenciosamente.

## Lançamentos

- Lançamentos são **append-only**: não há alteração nem exclusão.
- Tipos possíveis: `Credito` e `Debito`.
- Lançamento retroativo é permitido; lançamento com data futura é rejeitado.
- O registro de um lançamento **não conhece** a consolidação — `LancamentoService` não depende de `IConsolidacaoRepository` nem de `ConsolidacaoService`. Uma falha ou indisponibilidade da consolidação não impede o cadastro de novos lançamentos.

## Consolidação diária

- Só é possível consolidar datas anteriores a hoje (D0, o dia atual, permanece sempre aberto).
- Uma data sem nenhum lançamento não gera consolidação.
- Uma `ConsolidacaoDiaria` persistida representa **somente sucesso**. Não existe `StatusConsolidacao`, nem estado `Pendente` ou `Erro` persistido — se a consolidação falha, nada é gravado e o último consolidado válido (se existir) permanece intacto.

## Reconsolidação e watermark

Esta é uma das decisões técnicas mais relevantes do projeto.

Cada `ConsolidacaoDiaria` guarda `UltimoLancamentoIdConsolidado`: o maior `Id` de `Lancamento` que foi efetivamente considerado naquela consolidação. Uma data é considerada **pendente** de consolidação quando:

- possui lançamentos;
- é anterior a hoje;
- **e** (nunca foi consolidada **ou** existe `Lancamento.Id` maior que o `UltimoLancamentoIdConsolidado` já persistido).

Uma primeira versão da estratégia comparava `Lancamento.CriadoEm` com o timestamp da última consolidação. Essa abordagem foi descartada por permitir uma race condition:

```
consolidação lê os lançamentos até o Id 100
      ↓
enquanto isso, um novo lançamento entra com Id 101
      ↓
consolidação termina e salva o timestamp
      ↓
comparar CriadoEm com o timestamp salvo pode não detectar o Id 101
```

Como `Id` é gerado de forma monotônica pelo próprio SQLite, comparar `Lancamento.Id > UltimoLancamentoIdConsolidado` elimina essa ambiguidade: o lançamento 101, mesmo entrando durante o processamento, garante que a data volte a aparecer em `GET /api/consolidacoes/pendentes`.

## Concorrência

`ConsolidacoesDiarias` usa `Data` como chave natural. A persistência é feita por um **upsert condicional**, e a condição de proteção contra regressão participa da própria instrução SQL (não é um `SELECT` seguido de `UPDATE` em statements separados):

```
novoWatermark >= watermarkPersistido
```

Ou seja: se a consolidação A processou até o Id 100 e a consolidação B processou até o Id 101, e B salva primeiro, uma tentativa posterior de A salvar não sobrescreve o resultado de B — o watermark 101 permanece.

Não foi utilizado lock distribuído, Redis, fila/mensageria, nem foi necessário bloquear o cadastro de lançamentos para garantir essa proteção — o upsert condicional no SQLite foi suficiente para o cenário testado (ver seção [Performance](#performance)).

## Persistência

SQLite + Dapper, escolhidos por:

- não exigir servidor de banco externo;
- setup local imediato (arquivo único);
- ser suficiente para o escopo do desafio;
- manter o SQL explícito, sem camada de abstração de ORM.

O schema é criado automaticamente na inicialização por um script SQL simples (`src/FluxoCaixa.Infrastructure/Persistence/Scripts/schema.sql`), sem framework de migrations. O arquivo de banco local (`*.db`, `*.db-shm`, `*.db-wal`) não é versionado (ver `.gitignore`).

Esse trade-off é assumido explicitamente: SQLite tem limitações naturais de escrita concorrente em alta escala — os testes de performance deste projeto (seção abaixo) tornam esse ponto visível em vez de escondê-lo.

## API

| Método | Rota | Propósito | Retorno | Erros relevantes |
|---|---|---|---|---|
| `POST` | `/api/lancamentos` | Registrar lançamento | `201 Created` + `Location` | `400` (valor inválido, mais de 2 casas decimais, tipo inválido, data futura) |
| `GET` | `/api/lancamentos/{id}` | Consultar lançamento por Id | `200 OK` | `404` se não existir |
| `GET` | `/api/lancamentos?data={data}` | Listar lançamentos de uma data | `200 OK` | `400` se `data` não for informada |
| `GET` | `/api/consolidacoes/pendentes` | Listar datas que precisam consolidação | `200 OK` (array de datas) | — |
| `POST` | `/api/consolidacoes/{data}` | Consolidar (ou reconsolidar) uma data | `200 OK` | `400` para D0, data futura ou data sem lançamentos |
| `GET` | `/api/consolidacoes/{data}` | Consultar consolidação existente | `200 OK` | `404` se não existir (inclusive para D0/data futura) |

Erros são retornados como `ProblemDetails`. A resposta de consolidação não expõe `Status` (não existe) nem `UltimoLancamentoIdConsolidado` (mecanismo interno de consistência). Enums são representados como string no JSON (ex.: `"tipo": "Credito"`).

Este README não substitui o contrato completo — os detalhes de cada regra estão em [`docs/adr/ADR-004-Contratos-HTTP.md`](docs/adr/ADR-004-Contratos-HTTP.md).

## Como executar

Pré-requisito: **.NET 10 SDK estável** (a versão exata está fixada em [`global.json`](global.json); use `dotnet --version` para conferir).

```bash
dotnet restore
dotnet build
dotnet run --project src/FluxoCaixa.Api
```

Não é necessário instalar ou subir nenhum servidor de banco de dados — o SQLite é inicializado automaticamente (arquivo local, connection string em `appsettings.json`) na primeira execução.

O `dotnet run` imprime no console a URL em que a aplicação está escutando (por padrão, definida em `src/FluxoCaixa.Api/Properties/launchSettings.json`, tipicamente `http://localhost:5042`) — use a URL exibida no seu terminal, pois ela pode variar por ambiente.

Em ambiente de **Development**, um documento OpenAPI é publicado em `/openapi/v1.json` (`AddOpenApi()`/`MapOpenApi()`); o projeto não inclui uma interface Swagger UI.

## Exemplos de uso

Substitua `AAAA-MM-DD` por uma data válida conforme a operação (lançamento: `<=` hoje; consolidação: `<` hoje).

`localhost:5042` abaixo é apenas um exemplo — substitua pela URL efetivamente exibida pelo `dotnet run` no seu ambiente.

**Registrar um lançamento:**

```bash
curl -X POST http://localhost:5042/api/lancamentos \
  -H "Content-Type: application/json" \
  -d '{"data":"AAAA-MM-DD","valor":150.75,"tipo":"Credito"}'
```

**Consultar lançamentos de uma data:**

```bash
curl "http://localhost:5042/api/lancamentos?data=AAAA-MM-DD"
```

**Consolidar uma data (anterior a hoje, com lançamentos):**

```bash
curl -X POST http://localhost:5042/api/consolidacoes/AAAA-MM-DD
```

**Consultar a consolidação de uma data:**

```bash
curl http://localhost:5042/api/consolidacoes/AAAA-MM-DD
```

## Testes

```bash
dotnet test
```

Os testes estão organizados por nível, todos no projeto único `FluxoCaixa.Tests`:

| Nível | Pasta | O que valida |
|---|---|---|
| Domain | `Domain/` | Invariantes de `Lancamento` e `ConsolidacaoDiaria` |
| Application | `Application/` | Casos de uso com Fakes; independência entre `LancamentoService` e conceitos de consolidação; `TimeProvider` controlável |
| Integration/Api | `Integration/` | Contratos HTTP reais via `WebApplicationFactory` + SQLite real |
| Integration/Persistence | `Integration/Persistence/` | Comportamento real de Dapper/SQLite: upsert, watermark, concorrência, agregação |
| Performance | `Performance/` | Requisito não funcional de desempenho da consolidação |

Executar somente os testes funcionais (excluindo Performance):

```bash
dotnet test --filter "Category!=Performance"
```

Executar somente o teste oficial de Performance:

```bash
dotnet test --filter "Category=Performance&Diagnostico!=true"
```

Os testes de diagnóstico de performance (`Performance/Diagnostics/`) têm o trait `Diagnostico=true` e **não são necessários para validar o projeto** — servem apenas para localizar onde o custo de uma consolidação está concentrado (ver seção seguinte). Para executá-los isoladamente:

```bash
dotnet test --filter "Category=Performance&Diagnostico=true"
```

### O que os testes comprovam

Além de cobrir as invariantes do Domain, os testes demonstram diretamente propriedades arquiteturais exigidas pelo desafio: independência entre lançamento e consolidação, D0 sempre aberto, lançamento retroativo, reconsolidação por watermark, watermark não regressivo sob concorrência real (SQLite real, duas conexões concorrentes), contratos HTTP completos e o comportamento sob carga da consolidação. Não há medição de cobertura percentual — os testes foram escritos para demonstrar comportamento, não para atingir uma métrica.

## Performance

O teste oficial (`ConsolidacaoPerformanceTests`) dispara **50 requisições HTTP concorrentes** de `POST /api/consolidacoes/{data}` contra a aplicação real (Controller → Application → Domain → Repository → Dapper → SQLite), em dois cenários — **A) mesma data** e **B) datas diferentes** —, medindo cada requisição individualmente com `Stopwatch` e liberando todas por um gate assíncrono comum.

**Resultados observados** (3 execuções por cenário, sem escolher a melhor):

| Cenário | Execuções (throughput) | Mediana | Sucesso | Perda |
|---|---|---|---|---|
| Mesma data | 38,83 / 43,68 / 38,60 req/s | **38,83 req/s** | 50/50 em todas | 0% em todas |
| Datas diferentes | 22,15 / 60,53 / 22,22 req/s | **22,22 req/s** | 50/50 em todas | 0% em todas |

Em todas as execuções observadas: **0% de perda** (requisito de perda máxima de 5% atendido com folga), nenhuma corrupção de dado, nenhuma regressão de watermark, nenhum HTTP 5xx e nenhuma exceção de `SQLITE_BUSY`.

**"50 requisições concorrentes" não é o mesmo que "50 respostas concluídas por segundo".** O sistema absorveu o burst de 50 requisições simultâneas sem perder nenhuma, mas o *throughput* de conclusão sustentado de 50 req/s **não foi demonstrado de forma consistente** no ambiente local (variou entre ~22 e ~61 req/s conforme execução e cenário). Isso está documentado explicitamente, sem arredondar o resultado para cima.

### Diagnóstico do gargalo

Para entender onde o custo estava concentrado, foram medidos, isoladamente, os componentes do caso de uso de consolidação (ver `Performance/Diagnostics/`):

| Componente medido | Ordem de grandeza observada |
|---|---|
| `GET` de leitura (read-only) | milhares de req/s |
| Agregação isolada (`SUM`/`MAX(Id)`/`COUNT`, sem escrita) | milhares de operações/s |
| Escrita isolada no repositório (upsert, sem leitura) | dezenas a centenas de operações/s |
| `ConsolidacaoService` completo, sem HTTP (leitura + Domain + escrita) | ~42–93 operações/s |
| `POST` HTTP completo (o mesmo caso de uso, via HTTP) | faixa sobreposta ao `ConsolidacaoService` direto |

Nos experimentos realizados, as faixas observadas para o `ConsolidacaoService` direto e para o `POST` HTTP apresentaram sobreposição significativa. Os dados indicam que o pipeline HTTP **não aparece como o principal gargalo** — a limitação observada está relacionada principalmente ao **caso de uso completo (leitura de agregação seguida de escrita) executado concorrentemente sobre o mesmo arquivo SQLite**, combinada com uma variância alta do ambiente local (a mesma configuração produziu resultados diferentes entre execuções). Essa é a leitura que os experimentos sugerem — não uma conclusão estatística definitiva.

### Decisão de não otimizar artificialmente

Não foram adicionados, apenas para melhorar esse resultado: modo WAL, `busy_timeout` customizado, retry/Polly, `SemaphoreSlim`/locks globais, filas ou mensageria. A prioridade desta etapa foi revelar o comportamento real da arquitetura já implementada, não maquiar o experimento. Isso não é uma crítica a essas técnicas — todas seriam candidatas legítimas de avaliação **quando justificadas por um requisito real e por medições**, não adicionadas preventivamente.

## Principais decisões e trade-offs

As decisões arquiteturais detalhadas, com contexto e motivação completos, estão em [`docs/adr/`](docs/adr/). Destaques:

- [ADR-002 — Persistência](docs/adr/ADR-002-Persistencia.md): SQLite + Dapper e o desacoplamento entre registro de lançamento e consolidação.
- [ADR-004 — Contratos HTTP](docs/adr/ADR-004-Contratos-HTTP.md): endpoints, regras de status HTTP e o motivo de não expor status/watermark.
- [ADR-006 — Decisões de Implementação e Consistência](docs/adr/ADR-006-Decisoes-de-Implementacao-e-Consistencia.md): watermark por Id, upsert não regressivo, e as demais decisões finais que substituem versões anteriores.

**Trade-off do SQLite**: adequado para setup local, demonstração e para o escopo deste desafio; os testes de performance tornaram explícito que a escrita concorrente é o principal ponto de atenção para escalabilidade. Em um cenário produtivo com requisito de throughput sustentado mais elevado, uma evolução natural seria reavaliar a tecnologia de persistência — por exemplo, um banco relacional client/server. Como Domain e Application são desacoplados da tecnologia concreta de persistência (só a Infrastructure conhece Dapper/SQLite), o impacto dessa eventual substituição fica contido.

Esta aplicação **não está pronta para produção** tal como está — é uma solução para o desafio técnico, com escopo, limitações e trade-offs documentados de forma deliberada.

## Possíveis evoluções

- Banco relacional client/server, caso o requisito de throughput sustentado de escrita se confirme necessário.
- Observabilidade mais completa (hoje limitada a `ILogger<T>` nativo).
- Evolução do script de schema para uma ferramenta de migrations, se o schema crescer.
- Execução agendada/automática da consolidação, caso isso se torne um requisito (hoje é sempre disparada sob demanda via API).
- Testes de carga em ambiente controlado externo, complementando os experimentos locais deste projeto.
