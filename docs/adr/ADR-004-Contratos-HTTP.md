# ADR-004: Contratos HTTP

## Contexto

O projeto precisa expor os casos de uso de lançamentos e consolidação por meio de uma API HTTP, mantendo os contratos alinhados aos requisitos reais do sistema e às decisões já registradas sobre persistência (ADR-002) e camada Application (ADR-003).

## Decisão

A API utilizará Controllers. Os endpoints serão organizados em dois contextos: Lancamentos e Consolidacoes.

Não será implementado CRUD completo por convenção. Somente endpoints que possuam utilidade concreta para os requisitos e uso da aplicação serão expostos.

### Endpoints de lançamentos

#### Registrar lançamento

`POST /api/lancamentos`

Request conceitual:

```json
{
  "data": "2026-08-07",
  "valor": 150.75,
  "tipo": "Credito"
}
```

Response de sucesso — `201 Created`:

```json
{
  "id": 123,
  "data": "2026-08-07",
  "valor": 150.75,
  "tipo": "Credito",
  "criadoEm": "2026-08-07T15:30:00Z"
}
```

Regras:

- Valor deve ser maior que zero.
- Tipo deve representar um valor válido de `TipoLancamento`.
- Data deve ser válida.
- Lançamentos retroativos são permitidos.
- Lançamentos com data futura não são permitidos.
- Data do lançamento deve ser menor ou igual à data atual.

O registro de lançamento não deverá depender do fluxo de consolidação, conforme [ADR-002](ADR-002-Persistencia.md).

#### Consultar lançamento por Id

`GET /api/lancamentos/{id}`

Response de sucesso — `200 OK`: retorna o lançamento correspondente.

Caso o lançamento não exista: `404 Not Found`.

#### Consultar lançamentos por data

`GET /api/lancamentos?data=2026-08-07`

Response de sucesso — `200 OK`: retorna a coleção de lançamentos referentes à data informada.

Exemplo conceitual:

```json
[
  {
    "id": 101,
    "data": "2026-08-07",
    "valor": 100.00,
    "tipo": "Credito",
    "criadoEm": "2026-08-07T12:30:00Z"
  },
  {
    "id": 102,
    "data": "2026-08-07",
    "valor": 35.00,
    "tipo": "Debito",
    "criadoEm": "2026-08-07T14:10:00Z"
  }
]
```

A ordenação deve ser determinística. A definição exata poderá utilizar `CriadoEm` e/ou `Id` durante a implementação.

Não será criado neste momento um endpoint `GET /api/lancamentos` sem filtro. **`data` é um parâmetro obrigatório**: chamar `GET /api/lancamentos` sem o parâmetro `data` resulta em `400 Bad Request` (ver [ADR-006](ADR-006-Decisoes-de-Implementacao-e-Consistencia.md)).

Motivação:

- evita retornar todo o histórico sem necessidade;
- evita introduzir paginação apenas por convenção;
- mantém o contrato alinhado ao uso por data existente no domínio.

### Endpoints de consolidação

#### Listar datas que necessitam consolidação

`GET /api/consolidacoes/pendentes`

Response de sucesso — `200 OK`:

```json
[
  { "data": "2026-08-05" },
  { "data": "2026-08-06" }
]
```

O dia atual não será considerado elegível para consolidação.

Regra: `Data da consolidação <= D-1`.

O objetivo é manter D0 aberto para recebimento normal de lançamentos.

Uma data deverá ser identificada como necessitando consolidação quando possuir lançamentos, for anterior ao dia atual, e:

- não possuir consolidação; OU
- possuir consolidação, mas existir lançamento daquela data com Id maior que `UltimoLancamentoIdConsolidado`.

Não existe mais status de erro persistido; não há campo `Status`. A estratégia de reconsolidação por watermark de Id segue o [ADR-006](ADR-006-Decisoes-de-Implementacao-e-Consistencia.md).

#### Consolidar uma data

`POST /api/consolidacoes/{data}`

Exemplo: `POST /api/consolidacoes/2026-08-06`

A data será informada na rota. Não será criado um Request contendo somente a data caso nenhum outro dado seja necessário.

Response de sucesso — `200 OK`:

```json
{
  "data": "2026-08-06",
  "totalCreditos": 1500.00,
  "totalDebitos": 750.00,
  "saldo": 750.00,
  "consolidadoEm": "2026-08-07T15:40:00Z"
}
```

Não há campo `status` na resposta — `StatusConsolidacao` foi removido (ver [ADR-006](ADR-006-Decisoes-de-Implementacao-e-Consistencia.md)). `UltimoLancamentoIdConsolidado` é, por padrão, informação interna e não é exposta automaticamente no contrato.

Regras:

- Não permitir consolidação de D0.
- Não permitir consolidação de data futura.
- Lançamentos retroativos podem causar necessidade de nova consolidação.
- Caso a data não possua nenhum lançamento, não deverá ser criado um registro vazio de consolidação; a operação deverá ser rejeitada.

Tentativa de consolidar D0, data futura ou data sem lançamentos resulta em `400 Bad Request`.

#### Consultar consolidação por data

`GET /api/consolidacoes/{data}`

Response de sucesso — `200 OK`: retorna a consolidação persistida referente à data.

Caso não exista consolidação para a data: `404 Not Found`. **Essa regra vale inclusive quando a data consultada é D0 ou futura** — um GET consulta a existência de um recurso persistido, não executa a operação de consolidar; portanto nunca retorna `400` só por causa da data. `400 Bad Request` é reservado à tentativa de execução via `POST /api/consolidacoes/{data}` (ver [ADR-006](ADR-006-Decisoes-de-Implementacao-e-Consistencia.md)).

### Modelo da consolidação

A entidade `ConsolidacaoDiaria` deverá representar, no mínimo:

- Data (chave natural, sem Id artificial)
- TotalCreditos
- TotalDebitos
- Saldo
- UltimoLancamentoIdConsolidado
- ConsolidadoEm

A inclusão de `TotalCreditos` e `TotalDebitos` foi decidida por tornar o resultado da consolidação mais útil para consulta sem introduzir complexidade relevante.

A regra permanece: `Saldo = TotalCreditos - TotalDebitos`.

Ver [ADR-006](ADR-006-Decisoes-de-Implementacao-e-Consistencia.md) para o modelo final completo, incluindo a remoção de `StatusConsolidacao` e do Id artificial.

### Tipos de data e tempo

Data de negócio: utilizar `DateOnly` quando o conceito representar somente uma data de calendário.

Exemplos: `Lancamento.Data`, `ConsolidacaoDiaria.Data`.

Informações de rastreabilidade temporal: utilizar `DateTimeOffset` em UTC.

Exemplos: `Lancamento.CriadoEm`, `ConsolidacaoDiaria.ConsolidadoEm`.

Motivação:

- `DateOnly` expressa corretamente conceitos sem componente de horário;
- `DateTimeOffset` evita ambiguidades em informações temporais;
- persistir timestamps em UTC simplifica consistência e interoperabilidade.

### Contratos e entidades

Entidades de Domain não serão expostas diretamente pelos Controllers. Requests e Responses deverão possuir contratos próprios. Quando representarem somente dados, poderão ser implementados como records.

Enums nos contratos JSON deverão ser representados por string (ex.: `"tipo": "Credito"`), e não por valor numérico.

O Controller deverá permanecer responsável apenas por:

- HTTP;
- binding;
- chamada do Application Service;
- definição da resposta HTTP.

Regras de negócio não deverão ser implementadas no Controller.

### Tratamento de erros

A API utilizará os mecanismos convencionais do ASP.NET Core. `ProblemDetails` deverá ser preferido para respostas de erro estruturadas. Não criar infraestrutura personalizada de erro enquanto `ProblemDetails` for suficiente.

Status HTTP previstos:

- `201 Created`: lançamento criado;
- `200 OK`: consultas e consolidação executadas com sucesso;
- `400 Bad Request`: entrada ou regra inválida;
- `404 Not Found`: recurso solicitado inexistente;
- `500 Internal Server Error`: falha inesperada.

A implementação poderá utilizar status mais específicos quando houver justificativa semântica clara, desde que documentados e consistentes.

### Endpoints inicialmente previstos

- `POST /api/lancamentos`
- `GET /api/lancamentos/{id}`
- `GET /api/lancamentos?data={data}`
- `GET /api/consolidacoes/pendentes`
- `POST /api/consolidacoes/{data}`
- `GET /api/consolidacoes/{data}`

Não adicionar endpoints além desses sem necessidade concreta.

## Motivação

Os contratos HTTP devem representar os casos de uso reais do sistema. Não adicionar endpoints, DTOs ou operações apenas para completar um padrão CRUD.

## Consequências

### Ausência de CRUD completo

Vantagens:

- API menor;
- menor superfície de manutenção;
- contratos alinhados aos casos de uso;
- evita funcionalidades não exigidas.

Limitação:

- novos casos de consulta poderão exigir endpoints adicionais futuramente.

### Consulta de lançamentos somente por data

Vantagens:

- alinhada ao domínio;
- evita necessidade imediata de paginação;
- contrato simples.

Limitação:

- não suporta busca genérica por múltiplos filtros nesta versão.

### Persistência de TotalCreditos e TotalDebitos

Vantagens:

- consulta de consolidação mais informativa;
- evita recalcular detalhes já consolidados;
- baixo aumento de complexidade.

Limitação:

- adiciona dados derivados que precisam permanecer consistentes com a consolidação.
