# ADR-006: Decisões de Implementação e Consistência

## Contexto

Este ADR complementa e, em parte, substitui pontos das decisões arquiteturais anteriores (ADR-002 a ADR-005), resolvendo ambiguidades identificadas antes do início da implementação. Em particular, a estratégia original de reconsolidação baseada em comparação de timestamps (`CriadoEm` vs `AtualizadoEm`) mostrou-se suscetível a uma race condition e foi substituída por uma estratégia de watermark baseada no Id do lançamento. Como ainda não existe código de produção, esta revisão corrige diretamente a documentação anterior em vez de registrar uma migração.

O objetivo é manter a solução simples, explícita e coerente com as premissas já documentadas, reduzindo complexidade sempre que possível.

## Decisão

### 1. Modelo final de Lancamento

`Lancamento` permanece uma Entity.

```
Lancamento
- Id: long
- Data: DateOnly
- Valor: decimal
- Tipo: TipoLancamento
- CriadoEm: DateTimeOffset
```

- `Id` é gerado pelo SQLite utilizando `INTEGER PRIMARY KEY`.
- Lançamentos são append-only no escopo atual: não haverá alteração ou exclusão de lançamentos.
- `TipoLancamento` permanece enum com `Credito` e `Debito`.

### 2. Modelo final de ConsolidacaoDiaria

`ConsolidacaoDiaria` permanece uma Entity, mas sua identidade natural é a própria Data. Ela não possui Id artificial.

```
ConsolidacaoDiaria
- Data: DateOnly
- TotalCreditos: decimal
- TotalDebitos: decimal
- Saldo: decimal
- UltimoLancamentoIdConsolidado: long
- ConsolidadoEm: DateTimeOffset
```

- `Data` é a chave natural da consolidação; existe no máximo uma consolidação persistida por data.
- Não será utilizado Id artificial para `ConsolidacaoDiaria`.
- `StatusConsolidacao` deixa de existir no modelo planejado — não serão utilizados os valores `Pendente`, `Consolidado` ou `Erro` como estado persistido. Qualquer estrutura futura que ainda previsse `StatusConsolidacao.cs` deve ser removida da documentação.

### 3. Significado da consolidação persistida

Uma `ConsolidacaoDiaria` persistida representa somente uma consolidação concluída com sucesso.

Se uma consolidação falhar:

- não persistir uma consolidação inválida;
- não substituir uma consolidação válida anterior por um estado de erro;
- retornar o erro adequado;
- registrar a falha utilizando `ILogger<T>`;
- manter o último consolidado válido existente, caso exista.

Se nunca houve uma consolidação bem-sucedida, simplesmente não existe registro de `ConsolidacaoDiaria` para aquela data. Não será persistido estado de erro apenas para representar tentativa de processamento, nem criado histórico de tentativas.

### 4. Pendência e reconsolidação passam a ser derivadas

"Pendente" não é estado persistido. Uma data necessita consolidação quando:

- possui lançamentos;
- é anterior ao dia atual;
- e uma das seguintes condições é verdadeira:
  - A) não existe `ConsolidacaoDiaria` para aquela data; OU
  - B) existe `ConsolidacaoDiaria`, mas existe lançamento daquela data com Id maior que `UltimoLancamentoIdConsolidado`.

Expressão conceitual:

```
necessitaConsolidacao =
    existemLancamentos
    AND Data < Hoje
    AND (
        naoExisteConsolidacao
        OR MaxLancamentoIdDaData > UltimoLancamentoIdConsolidado
    )
```

D0 permanece aberto e não é elegível para consolidação. Datas futuras não são elegíveis.

### 5. Substituição da comparação temporal por watermark de Id

A estratégia anterior baseada em `Lancamento.CriadoEm > ConsolidacaoDiaria.AtualizadoEm` está revogada. Não serão utilizados timestamps para determinar consistência ou necessidade de reconsolidação.

Motivação: existe race condition possível quando um lançamento é inserido enquanto uma consolidação está sendo processada.

Exemplo do problema antigo:

```
10:00:00 consolidação inicia
10:00:01 consolidação lê os lançamentos
10:00:02 novo lançamento retroativo é registrado
10:00:03 consolidação salva resultado e AtualizadoEm = 10:00:03
```

Nesse caso, comparar `CriadoEm` com `AtualizadoEm` poderia deixar de identificar o lançamento ocorrido durante a consolidação. A solução definitiva é baseada em watermark pelo Id dos lançamentos, que é monotônico e gerado atomicamente pelo SQLite, eliminando essa ambiguidade temporal.

### 6. UltimoLancamentoIdConsolidado

Durante uma consolidação, deverão ser considerados: `TotalCreditos`, `TotalDebitos`, `Saldo` e o maior Id de `Lancamento` efetivamente considerado naquela consolidação. Esse maior Id será persistido em `UltimoLancamentoIdConsolidado`.

Exemplo: lançamentos considerados Id 100, 101, 102 → `UltimoLancamentoIdConsolidado = 102`. Posteriormente entra um lançamento Id 103 na mesma data consolidada: como `103 > 102`, a data volta automaticamente a ser identificada como necessitando consolidação.

`CriadoEm` continua existindo apenas para rastreabilidade e não deverá ser usado como mecanismo de versionamento ou consistência da consolidação.

### 7. Leitura consistente durante a consolidação

Os totais financeiros e `UltimoLancamentoIdConsolidado` devem representar o mesmo conjunto de lançamentos. Deve-se evitar realizar consultas independentes que possam enxergar conjuntos diferentes de dados devido a concorrência.

Conceitualmente, a operação deve obter, para uma determinada data, a soma dos créditos, a soma dos débitos e o maior Id considerado a partir de um conjunto consistente de lançamentos. A estratégia técnica exata deverá utilizar recursos simples e apropriados ao SQLite/Dapper, sem introduzir infraestrutura externa.

### 8. Concorrência entre consolidações

`ConsolidacoesDiarias` utiliza Data como chave única. A persistência continuará utilizando upsert atômico.

Além disso, uma consolidação antiga não poderá sobrescrever uma consolidação mais nova.

Exemplo: Request A consolida até Lançamento Id 100; Request B consolida até Lançamento Id 101 e termina primeiro, persistindo `UltimoLancamentoIdConsolidado = 101`. Quando A termina depois, não poderá sobrescrever o resultado mais recente com `UltimoLancamentoIdConsolidado = 100`.

O upsert deverá respeitar conceitualmente:

```
novo.UltimoLancamentoIdConsolidado >= atual.UltimoLancamentoIdConsolidado
```

Somente uma consolidação com watermark igual ou superior poderá atualizar a existente.

Objetivos: evitar consolidação obsoleta sobrescrevendo uma mais nova; impedir registros duplicados; manter estado consistente sob concorrência; suportar chamadas simultâneas para a mesma data sem lock distribuído.

Não introduzir Redis, lock distribuído, RabbitMQ, fila, Domain Events ou coordenação externa.

**Provider SQLite:** o acesso será realizado com Dapper + `Microsoft.Data.Sqlite`. Não utilizar `System.Data.SQLite` ou outro provider alternativo sem necessidade — `Microsoft.Data.Sqlite` tem integração natural com o ecossistema .NET, atende ao que o Dapper precisa e reduz ambiguidade durante a implementação. Esta é uma decisão técnica de implementação e não exige ADR próprio.

**Configurações específicas de concorrência do SQLite** (modo WAL, `busy_timeout`, retry customizado, PRAGMAs adicionais) não são fechadas antecipadamente por este ADR. A regra arquitetural — a aplicação deve permanecer consistente sob concorrência, via Data como chave natural, upsert atômico e watermark não regressivo — já está fechada e é obrigatória. A configuração específica do SQLite para sustentar essa regra sob carga real poderá ser ajustada durante a implementação, de forma proporcional ao comportamento observado nos testes de `Integration/Persistence` e `Performance`, sem que isso represente uma decisão arquitetural pendente.

### 9. Consolidações de dias diferentes são independentes

Cada dia inicia conceitualmente com saldo zero. Cada consolidação considera somente os lançamentos daquela própria data.

Regra: `Saldo = TotalCreditos - TotalDebitos`, sem utilizar saldo de dia anterior.

Não existirão `SaldoAnterior`, `SaldoInicial` herdado, `SaldoAcumulado` ou dependência entre consolidações de datas diferentes.

Exemplo: 05/08 com Creditos = 1000, Debitos = 200 → Saldo = 800. 06/08 com Creditos = 100, Debitos = 350 → Saldo = -250 (não 550). O sistema consolida movimentação diária e não representa posição bancária acumulada. Dias diferentes podem ser processados independentemente.

### 10. Representação monetária

Domain, Application e contratos HTTP utilizam `decimal`. SQLite persiste valores monetários em centavos utilizando `INTEGER`. A Infrastructure realiza a conversão.

Valores monetários aceitos devem possuir no máximo duas casas decimais. Exemplos válidos: `10`, `10.5`, `10.50`, `150.75`. Exemplo inválido: `10.999`.

Não arredondar silenciosamente valores com mais de duas casas decimais — a entrada deve ser rejeitada como inválida. Conversões entre `decimal` e centavos devem evitar perda silenciosa de precisão ou overflow.

A persistência em centavos é detalhe de Infrastructure e não deve vazar para Domain ou contratos HTTP.

**A regra de no máximo duas casas decimais é uma invariante do Domain, não uma validação de Controller/formato de payload.** `Lancamento` deve impedir a criação de um estado inválido — a validação não pode depender de regex sobre o JSON recebido nem de formatação textual na fronteira HTTP. A API pode traduzir a falha de validação do Domain para `ProblemDetails`, mas quem decide se o valor é válido é o Domain.

### 11. Tempo e TimeProvider

`TimeProvider` continua sendo utilizado, mas pertence à **Application**, não ao Domain. `TimeProvider` não deve ser injetado diretamente em entidades do Domain.

Fluxo conceitual: Application consulta `TimeProvider` → obtém Hoje/Agora → passa valores explícitos (`DateOnly`, `DateTimeOffset`) para o Domain. O Domain recebe apenas tipos simples (`DateOnly hoje`, `DateTimeOffset criadoEm`/`consolidadoEm`) quando precisa desses valores para aplicar suas regras — nunca `TimeProvider` em si. Assim o Domain permanece independente de DI, do relógio do sistema e de qualquer detalhe de infraestrutura/plataforma além dos tipos básicos que utiliza.

Datas de negócio como Hoje, D0, D-1 e validação de data futura devem considerar a data **local** obtida por meio do `TimeProvider`. Timestamps de rastreabilidade continuam em UTC.

- `Lancamento.Data`, `ConsolidacaoDiaria.Data` → `DateOnly` baseado na data de negócio (local).
- `Lancamento.CriadoEm`, `ConsolidacaoDiaria.ConsolidadoEm` → `DateTimeOffset` em UTC.

`TimeProvider` permite testes determinísticos na Application. Não espalhar `DateTime.Now` ou `DateTime.UtcNow` diretamente pelo código.

### 12. Repository interfaces mudam de camada

A decisão anterior que colocava `ILancamentoRepository` e `IConsolidacaoRepository` dentro de `FluxoCaixa.Domain` está revogada. Essas abstrações pertencem à camada Application, pois são utilizadas pelos Application Services para executar casos de uso.

```
FluxoCaixa.Domain
├── Entities
│   ├── Lancamento.cs
│   └── ConsolidacaoDiaria.cs
│
└── Enums
    └── TipoLancamento.cs

FluxoCaixa.Application
├── Abstractions
│   └── Persistence
│       ├── ILancamentoRepository.cs
│       └── IConsolidacaoRepository.cs
│
├── Lancamentos
└── Consolidacoes
```

O Domain não deve conhecer Repository, banco, Dapper, SQLite, Application, Infrastructure ou Api.

Dependências conceituais: `Domain ← Application ← Infrastructure / Api` (conforme composição necessária). A Infrastructure implementa as abstrações de persistência definidas pela Application.

### 13. Application Services

Permanece a decisão de utilizar Application Services explícitos. Não utilizar MediatR, CQRS formal, Commands/Handlers apenas por padrão, AutoMapper ou Repository genérico.

Também não criar interfaces como `ILancamentoService`/`IConsolidacaoService` enquanto existir somente uma implementação e nenhuma necessidade concreta de abstração. `LancamentoService` e `ConsolidacaoService` podem ser utilizados diretamente via DI.

### 14. Async e CancellationToken

Operações de I/O deverão utilizar `async`/`await`. Métodos assíncronos que executem I/O deverão propagar `CancellationToken` quando aplicável — principalmente em Controllers, Application Services e Repositories.

Não criar async artificial em operações puramente de domínio.

### 15. Observabilidade

Utilizar somente `ILogger<T>` nativo. Registrar informações relevantes, especialmente: criação de lançamento, início da consolidação, conclusão da consolidação, falha da consolidação.

Não adicionar Serilog, OpenTelemetry ou plataforma externa de logs.

### 16. Contratos HTTP

Permanecem previstos:

- `POST /api/lancamentos`
- `GET /api/lancamentos/{id}`
- `GET /api/lancamentos?data={data}`
- `GET /api/consolidacoes/pendentes`
- `POST /api/consolidacoes/{data}`
- `GET /api/consolidacoes/{data}`

`POST /api/lancamentos` retorna `201 Created` e deve apontar para `GET /api/lancamentos/{id}` quando apropriado. GET de recurso inexistente retorna `404 Not Found`. Tentativa de consolidar (`POST`) D0, data futura ou data sem lançamentos deve resultar em `400 Bad Request`.

**`GET /api/consolidacoes/{data}` para D0 ou data futura:** um GET é uma consulta sobre a existência de um recurso persistido, não uma tentativa de executar a operação de consolidar. Se não existir `ConsolidacaoDiaria` para a data — seja porque nunca foi consolidada, seja porque a data é D0 ou futura (que nunca terão consolidação) — a resposta é `404 Not Found`. Não retornar `400` apenas porque a data é D0 ou futura em uma consulta GET; `400` é reservado para a tentativa de execução via `POST`.

**`GET /api/lancamentos` sem o parâmetro `data`:** `data` é obrigatório neste endpoint. A ausência do parâmetro resulta em `400 Bad Request`. Não existe, nesta versão, endpoint de listagem irrestrita de todos os lançamentos — evita retornar todo o histórico sem necessidade, evita paginação antecipada e mantém o contrato explícito.

Utilizar `ProblemDetails` para erros estruturados quando adequado. Entidades de Domain não são expostas diretamente como contratos HTTP.

Enums nos contratos JSON deverão ser representados por string (ex.: `"tipo": "Credito"`, não valor numérico).

### 17. Resposta de consolidação

Como `StatusConsolidacao` foi removido, respostas de consolidação não deverão conter campo `status`.

```json
{
  "data": "2026-08-06",
  "totalCreditos": 1500.00,
  "totalDebitos": 750.00,
  "saldo": 750.00,
  "consolidadoEm": "..."
}
```

`UltimoLancamentoIdConsolidado` existe principalmente como mecanismo interno de consistência. A implementação deve avaliar se ele será exposto publicamente no contrato HTTP; por padrão, deve ser tratado como informação interna, não exposta automaticamente apenas porque está persistida.

### 18. Testes afetados pelas novas decisões

`FluxoCaixa.Tests` permanece um único projeto, organizado em:

```
FluxoCaixa.Tests
├── Domain
├── Application
├── Integration
│   ├── Api
│   └── Persistence
└── Performance
```

Não é criado um projeto separado para Infrastructure. Testes que precisam provar comportamento real do SQLite/Dapper (upsert atômico, restrição de unicidade, watermark não regressivo, concorrência entre consolidações da mesma data, leitura consistente de totais + watermark, conversão decimal ↔ centavos, preservação do consolidado válido quando uma nova tentativa falha) ficam em `Integration/Persistence` e utilizam SQLite real de teste — Fakes continuam apropriados apenas para testes isolados de Application. Testes de contrato HTTP ficam em `Integration/Api`. `Performance` permanece exclusivamente para o cenário de ~50 req/s e não substitui `Integration/Persistence`.

Devem ser removidos testes baseados em: Status Erro, Status Pendente, `CriadoEm > AtualizadoEm`, `StatusConsolidacao`.

Devem ser adicionados/previstos testes que demonstrem:

1. Consolidação inexistente + lançamentos existentes → data precisa consolidação.
2. Consolidação existente e nenhum lançamento com Id superior ao watermark → data não precisa consolidação.
3. Novo lançamento retroativo com Id superior → data volta a precisar consolidação.
4. Reconsolidação → atualiza totais e `UltimoLancamentoIdConsolidado`.
5. Lançamento inserido durante uma consolidação → não deve desaparecer silenciosamente do mecanismo de pendência.
6. Duas consolidações concorrentes terminando fora de ordem → resultado com watermark menor não pode sobrescrever resultado mais novo.
7. Consolidação falha quando já existe consolidado válido → consolidado anterior permanece armazenado.
8. Valores com mais de duas casas decimais → rejeitados.
9. Conversão monetária → mantém precisão esperada.
10. Consolidação de um dia → não utiliza saldo de outro dia.
11. D0 → não elegível.
12. Data futura → não elegível / lançamento futuro rejeitado.
13. Cenário de aproximadamente 50 requisições por segundo → conforme ADR-005.

### 19. Teste de concorrência / 50 requisições

A estratégia de testes de aproximadamente 50 requisições por segundo permanece, tratada como evidência reproduzível do comportamento da aplicação no escopo do desafio, não como benchmark científico ou garantia de produção.

O cenário deve considerar concorrência real: chamadas concorrentes para a mesma data não podem gerar registros duplicados, permitir que uma consolidação antiga sobrescreva uma mais nova, nem deixar a aplicação em estado inconsistente. Datas diferentes permanecem independentes. Não introduzir infraestrutura distribuída apenas para fazer o teste passar.

### 20. Estrutura física prevista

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

### Impactos na persistência

- Valores monetários serão persistidos em centavos utilizando `INTEGER`.
- `ConsolidacoesDiarias.Data` é a chave natural, com restrição `UNIQUE`/`PRIMARY KEY`; não há Id artificial.
- `Lancamentos` deverá permitir consulta eficiente por Data.
- A persistência de `ConsolidacaoDiaria` deverá utilizar upsert atômico por Data, respeitando a regra de watermark não regressivo (item 8).
- A Infrastructure será responsável por traduzir os detalhes de persistência para os tipos utilizados pelo Domain.
- Acesso via Dapper + `Microsoft.Data.Sqlite` (item 8).

## Motivação

Detalhes técnicos devem preservar as propriedades centrais já definidas para a solução: Domain sem dependência de persistência; lançamentos append-only; consolidação somente de sucesso; ausência de status artificial; pendência derivada; watermark por Id; concorrência protegida contra escrita obsoleta; dias independentes; dinheiro representado com precisão; `TimeProvider` para regras temporais; Application Services explícitos; infraestrutura mínima; testes orientados às premissas do desafio.

A revisão reduz complexidade em vez de aumentá-la: elimina o enum `StatusConsolidacao` e o Id artificial de `ConsolidacaoDiaria`, e substitui uma comparação temporal frágil por um watermark monotônico simples.

## Consequências

### Watermark por Id em vez de comparação temporal

Vantagens: elimina a race condition entre inserção de lançamento e processamento de consolidação; Id é monotônico e gerado atomicamente pelo SQLite; comparação simples (`>`) sem ambiguidade de fuso ou precisão de timestamp.

Limitação: exige capturar o maior Id efetivamente considerado em cada consolidação e propagá-lo de forma consistente com os totais calculados.

### Consolidação somente de sucesso (sem Status)

Vantagens: modelo mais simples; ausência de registros que representam apenas tentativas; nenhuma ambiguidade entre "nunca consolidado" e "consolidado com erro".

Limitação: falhas não ficam persistidas para auditoria — dependem do logging via `ILogger<T>`.

### ConsolidacaoDiaria sem Id artificial

Vantagens: Data já é identificador natural e único; evita chave redundante.

Limitação: operações de persistência (upsert) devem ser feitas por Data em vez de por Id.

### Valores monetários em centavos

Vantagens: representação exata na persistência; evita ponto flutuante; simples para valores com duas casas decimais.

Limitações: exige conversão na Infrastructure; assume precisão monetária de duas casas decimais para o domínio atual.

### TimeProvider

Vantagens: testes determinísticos; recurso nativo da plataforma; centraliza dependência temporal.

Limitação: adiciona uma dependência explícita de relógio aos casos de uso que dependem do tempo.

### Upsert com watermark não regressivo

Vantagens: operação atômica; reduz janela de concorrência; impede que uma consolidação obsoleta sobrescreva uma mais recente; aproveita recurso do mecanismo de persistência.

Limitação: parte da estratégia é específica da tecnologia de banco escolhida.

### Consolidações independentes por data

Vantagens: dias podem ser processados isoladamente; reconsolidação de um dia não exige processamento de outros; menor acoplamento temporal; concorrência entre datas diferentes é naturalmente simplificada.

Limitação: a consolidação não representa posição financeira acumulada.

### Repository interfaces na Application

Vantagens: Domain permanece livre de qualquer conhecimento de persistência; as abstrações ficam junto de quem as consome (Application Services).

Limitação: nenhuma relevante identificada para o escopo atual.

### Validação monetária como invariante do Domain

Vantagens: `Lancamento` nunca existe em estado inválido, independentemente de qual camada o está criando (Controller, teste, seed futuro); a regra de negócio fica num único lugar, testável isoladamente sem HTTP.

Limitação: nenhuma relevante identificada — é a aplicação direta do princípio de que o Domain protege suas próprias invariantes.

### TimeProvider na Application, não no Domain

Vantagens: o Domain permanece um conjunto de tipos simples, sem depender de abstrações de plataforma/DI; testes de Domain não precisam de `TimeProvider` algum, apenas de valores (`DateOnly`, `DateTimeOffset`) diretos.

Limitação: a Application precisa lembrar de consultar o `TimeProvider` e repassar os valores corretos ao Domain em cada caso de uso que dependa de tempo.
