# ADR-003: Camada Application

## Contexto

O projeto precisa de uma camada que represente e orquestre os casos de uso do sistema, coordenando entidades de domínio e interfaces de persistência, sem misturar preocupações HTTP (Api) ou de acesso a dados (Infrastructure). O desafio prioriza código explícito, simplicidade e proporcionalidade das decisões técnicas ao tamanho do problema.

## Decisão

A camada Application será organizada por contexto funcional, utilizando Application Services explícitos para representar e orquestrar os casos de uso.

Estrutura conceitual inicial:

```
FluxoCaixa.Application
├── Lancamentos
│   ├── LancamentoService.cs
│   ├── CriarLancamentoRequest.cs
│   └── LancamentoResponse.cs
│
└── Consolidacoes
    ├── ConsolidacaoService.cs
    ├── ConsolidarDiaRequest.cs
    └── ConsolidacaoResponse.cs
```

A estrutura poderá sofrer pequenos ajustes durante a implementação caso os casos de uso demonstrem necessidade concreta, sem alterar o princípio arquitetural definido neste ADR.

> **Atualizado pelo [ADR-006](ADR-006-Decisoes-de-Implementacao-e-Consistencia.md):** as interfaces `ILancamentoRepository` e `IConsolidacaoRepository` pertencem à camada Application (em `FluxoCaixa.Application/Abstractions/Persistence`), e não ao Domain. Essa correção evita que o Domain conheça qualquer conceito de persistência.

### Responsabilidades

`LancamentoService` será responsável por orquestrar os casos de uso relacionados aos lançamentos. Inicialmente:

- registrar um lançamento;
- consultar lançamentos somente se houver necessidade concreta para os requisitos da API.

`ConsolidacaoService` será responsável por orquestrar os casos de uso relacionados à consolidação. Inicialmente:

- listar datas que necessitam consolidação;
- consolidar uma determinada data;
- consultar a consolidação de uma data.

### Fluxo entre camadas

A API será responsável pelas preocupações HTTP.

Controllers:

- recebem requests HTTP;
- realizam a tradução necessária para os contratos da Application;
- chamam o Application Service correspondente;
- transformam o resultado em resposta HTTP.

Controllers não devem conter regras de negócio.

A Application:

- representa e orquestra casos de uso;
- coordena entidades e interfaces necessárias;
- não conhece detalhes de persistência.

O Domain:

- contém entidades, regras e conceitos centrais do negócio;
- não depende de Application, Infrastructure ou Api.

A Infrastructure:

- implementa as interfaces de persistência definidas pelo núcleo da aplicação;
- contém os detalhes relacionados a SQLite e Dapper.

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

### Caso de uso: registrar lançamento

Fluxo conceitual:

```
POST /api/lancamentos
    ↓
LancamentosController
    ↓
LancamentoService
    ↓
Lancamento
    ↓
ILancamentoRepository
```

O fluxo de registro de lançamento não deverá depender do serviço ou repositório de consolidação, conforme decisão já registrada no [ADR-002](ADR-002-Persistencia.md).

### Caso de uso: consolidar dia

Fluxo conceitual:

```
Endpoint de consolidação
    ↓
ConsolidacoesController
    ↓
ConsolidacaoService
    ↓
ILancamentoRepository
    ↓
regra de cálculo da consolidação
    ↓
IConsolidacaoRepository
```

A regra de cálculo do saldo é uma regra de domínio:

```
Saldo = total de créditos - total de débitos
```

Não será criado um Domain Service exclusivamente para essa operação enquanto a complexidade da regra não justificar essa abstração. A implementação deverá buscar a solução mais simples que mantenha essa regra pertencente ao domínio.

### DTOs e contratos

Requests e Responses serão tipos próprios da camada Application. Quando representarem apenas transporte de dados, sem identidade ou comportamento próprio, poderão ser implementados como records.

Entidades de domínio continuarão sendo classes. Entidades do Domain não deverão ser expostas diretamente como contratos HTTP.

### MediatR

MediatR não será utilizado.

Motivação:

- a quantidade atual de casos de uso não justifica a infraestrutura adicional;
- Application Services explícitos são suficientes para o problema;
- reduz dependências e cerimônia;
- mantém o fluxo de execução simples de navegar e depurar.

Essa decisão não representa rejeição ao padrão Mediator ou à biblioteca MediatR de forma geral. A adoção poderia ser reavaliada caso a quantidade e complexidade dos casos de uso crescessem significativamente.

### CQRS

Não será implementado CQRS formal. Comandos e consultas existem conceitualmente, mas não será criada infraestrutura específica de Commands, Queries e Handlers enquanto não houver necessidade concreta.

Não criar neste momento estruturas como:

- `CriarLancamentoCommand`;
- `CriarLancamentoCommandHandler`;
- Query Handlers;
- pipelines de behaviors;
- abstrações genéricas de Handler.

### Mapeamento

Não será adicionada biblioteca de mapeamento neste momento. Mapeamentos simples entre Requests, entidades e Responses deverão ser explícitos. Bibliotecas como AutoMapper somente seriam consideradas caso o volume e repetição de mapeamentos justificassem a dependência.

### Validação

Validações diretamente relacionadas às invariantes do domínio devem ser protegidas pelo Domain. Validações relacionadas ao formato e contrato de entrada pertencem à fronteira da aplicação/API. Não será adicionada biblioteca externa de validação enquanto as validações existentes puderem ser expressas de maneira simples com os recursos da plataforma.

## Motivação

Preferir código explícito e fácil de navegar a abstrações introduzidas antecipadamente. A arquitetura deve crescer em resposta à complexidade real do problema, e não antecipar complexidade futura.

## Consequências

### Application Services

Vantagens:

- fluxo explícito;
- baixa cerimônia;
- fácil navegação;
- fácil depuração;
- simples de testar.

Limitações:

- services podem crescer caso muitos casos de uso sejam adicionados;
- uma futura evolução pode exigir separação mais granular dos casos de uso.

### Ausência de MediatR/CQRS formal

Vantagens:

- menos dependências;
- menos abstrações;
- menor curva de entendimento;
- fluxo de execução direto.

Limitações:

- não há pipeline centralizado de behaviors;
- caso o sistema cresça, alguns casos de uso poderão exigir reorganização.

### Mapeamento explícito

Vantagens:

- comportamento visível;
- ausência de configuração implícita;
- nenhuma dependência adicional.

Limitações:

- pode gerar repetição caso a quantidade de DTOs cresça significativamente.
