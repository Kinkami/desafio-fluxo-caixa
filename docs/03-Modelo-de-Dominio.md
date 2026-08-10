# Modelo de Domínio

## Estrutura inicial aprovada

```
FluxoCaixa.Domain
├── Entities
│   ├── Lancamento.cs
│   └── ConsolidacaoDiaria.cs
├── Enums
│   └── TipoLancamento.cs
└── Exceptions
```

> Atualizado pelo [ADR-006](adr/ADR-006-Decisoes-de-Implementacao-e-Consistencia.md): `StatusConsolidacao.cs` foi removido do modelo planejado (o enum deixou de existir) e `ILancamentoRepository`/`IConsolidacaoRepository` foram movidos para `FluxoCaixa.Application/Abstractions/Persistence`, pois o Domain não deve conhecer nenhum conceito de persistência.

## Lancamento

- É uma entidade.
- Representa um fato financeiro.
- Possui identidade própria.
- Conceitos previstos: Id (`long`), Data (`DateOnly`), Valor (`decimal`), Tipo (`TipoLancamento`) e CriadoEm (`DateTimeOffset`, UTC).
- Valor deve ser maior que zero e possuir no máximo duas casas decimais; essa é uma invariante protegida pelo próprio `Lancamento` — não uma validação de Controller ou de formato do payload HTTP. Valores inválidos são rejeitados, nunca arredondados silenciosamente.
- Regras que dependem de "hoje" (ex.: data não pode ser futura) recebem o valor já calculado (`DateOnly hoje`) de quem chama — `Lancamento` não injeta nem conhece `TimeProvider` (ver [ADR-006](adr/ADR-006-Decisoes-de-Implementacao-e-Consistencia.md)).

## ConsolidacaoDiaria

- É uma entidade, mas sua identidade natural é a própria Data — não possui Id artificial.
- Representa exclusivamente uma consolidação concluída com sucesso para determinada data.
- Conceitos previstos: Data (`DateOnly`, chave natural), TotalCreditos (`decimal`), TotalDebitos (`decimal`), Saldo (`decimal`), UltimoLancamentoIdConsolidado (`long`) e ConsolidadoEm (`DateTimeOffset`, UTC).
- Cada consolidação representa exclusivamente a movimentação financeira da própria data; não existe dependência entre a consolidação de um dia e a de outro (sem `SaldoAnterior`, `SaldoInicial` ou `SaldoAcumulado`).
- Se uma consolidação falhar, nada é persistido: não existe registro de erro nem substituição de uma consolidação válida anterior. A falha é apenas registrada via `ILogger<T>`. Se nunca houve consolidação bem-sucedida, simplesmente não existe registro para aquela data.

Ver [ADR-006](adr/ADR-006-Decisoes-de-Implementacao-e-Consistencia.md).

## TipoLancamento

- Será inicialmente um enum.
- Valores previstos: Credito e Debito.
- Não será transformado em objeto de domínio enquanto não existir comportamento próprio que justifique isso.

## StatusConsolidacao (removido)

O enum `StatusConsolidacao` foi eliminado do modelo planejado pelo [ADR-006](adr/ADR-006-Decisoes-de-Implementacao-e-Consistencia.md); nenhum estado de consolidação (`Pendente`, `Consolidado` ou `Erro`) é persistido. Uma `ConsolidacaoDiaria` persistida representa, por si só, sucesso. A condição de pendência (necessidade de consolidação) é derivada no momento da consulta, comparando o Id dos lançamentos com `UltimoLancamentoIdConsolidado` — não é um estado persistido.

## Value Objects

- Não serão introduzidos neste momento.
- Embora conceitos como Money possam ser candidatos em um domínio financeiro maior, um decimal atende ao escopo atual sem complexidade adicional.
- O Domain trabalha exclusivamente com `decimal`; a persistência em centavos (`INTEGER`) é detalhe da Infrastructure e não deve vazar para o Domain (ver [ADR-006](adr/ADR-006-Decisoes-de-Implementacao-e-Consistencia.md)).

## Aggregate Root

- Lancamento pode ser entendido conceitualmente como raiz de seu próprio agregado por não depender de outras entidades.
- Não será criada abstração específica de Aggregate Root.
- O conceito não deve gerar código adicional sem necessidade.

## Não utilizar neste momento

- Domain Events;
- Aggregate complexo;
- Repository genérico;
- Specification Pattern;
- UnitOfWork genérico;
- Abstrações Base;
- Value Objects artificiais;
- `StatusConsolidacao` (removido — ver [ADR-006](adr/ADR-006-Decisoes-de-Implementacao-e-Consistencia.md));
- Id artificial para `ConsolidacaoDiaria` (a Data é a chave natural).

## Consolidação

Decisões atuais:

- Lançamentos e consolidação são responsabilidades independentes.
- Falha da consolidação não pode impedir o cadastro de novos lançamentos.
- A consolidação poderá ser executada manualmente por data.
- Não existe necessidade atual de Cron Job, Scheduler ou fila para disparar a consolidação.
- Uma consolidação persistida representa somente sucesso; não existe estado "Erro" persistido nem "Pendente" — a condição de pendência é sempre derivada, comparando o Id dos lançamentos com `UltimoLancamentoIdConsolidado`.
- Não será criado histórico detalhado de tentativas ou status específico de "Reprocessado" neste momento.
- Reprocessamentos poderão utilizar o mesmo fluxo de consolidação.
- A estratégia para identificar datas que necessitam nova consolidação após lançamento retroativo utiliza watermark pelo Id do lançamento, definida no [ADR-006](adr/ADR-006-Decisoes-de-Implementacao-e-Consistencia.md) (substitui a estratégia original por comparação de timestamps do [ADR-002](adr/ADR-002-Persistencia.md)).
- Os valores calculados efetivamente persistidos são TotalCreditos, TotalDebitos, Saldo e UltimoLancamentoIdConsolidado (ver [ADR-006](adr/ADR-006-Decisoes-de-Implementacao-e-Consistencia.md)).