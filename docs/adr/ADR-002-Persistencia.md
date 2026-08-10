# ADR-002: Persistência

## Contexto

O projeto precisa persistir lançamentos financeiros e consolidações diárias. O desafio prioriza simplicidade, baixo número de pré-requisitos para execução e proporcionalidade das decisões técnicas ao tamanho do problema. Também é requisito não funcional que o registro de lançamentos continue funcionando mesmo que a consolidação esteja indisponível ou falhe.

## Decisão

Será utilizado SQLite como banco de dados, com acesso a dados realizado via Dapper.

A escolha não representa uma afirmação de que Dapper seja superior ao Entity Framework Core de forma geral. A decisão considera especificamente o tamanho, os requisitos e os objetivos deste projeto.

### Inicialização do banco

- Será utilizado um script SQL simples para criação inicial da estrutura.
- Não será adotado framework de migrations neste momento.
- A localização exata do script será definida durante a implementação da camada Infrastructure.

### Modelo de persistência inicial

Tabela `Lancamentos`:

- Id
- Data
- Valor
- Tipo
- CriadoEm

Tabela `ConsolidacoesDiarias`:

- Data (chave natural, sem Id artificial)
- TotalCreditos
- TotalDebitos
- Saldo
- UltimoLancamentoIdConsolidado
- ConsolidadoEm

> Atualizado pelo [ADR-006](ADR-006-Decisoes-de-Implementacao-e-Consistencia.md): `ConsolidacaoDiaria` não possui Id artificial (Data é a chave natural) e não possui campo `Status`/`AtualizadoEm` — uma consolidação persistida representa somente uma consolidação concluída com sucesso, identificada por `UltimoLancamentoIdConsolidado` e `ConsolidadoEm`.

### Restrições e índices

- `ConsolidacoesDiarias.Data` é a chave natural, com restrição de unicidade (no máximo um registro por Data).
- `Lancamentos` deverá permitir consulta eficiente por Data.
- A definição técnica exata dos índices será realizada junto ao script de criação do banco.

### Rastreabilidade

`CriadoEm` (em `Lancamentos`) e `ConsolidadoEm` (em `ConsolidacoesDiarias`) serão mantidos por fornecerem rastreabilidade básica e auxílio ao diagnóstico com baixo custo de complexidade.

Não serão introduzidos neste momento:

- histórico completo de alterações;
- usuário responsável pela alteração;
- versionamento de registros;
- histórico de tentativas de consolidação;
- mecanismos genéricos de auditoria.

### Reconsolidação de lançamentos retroativos

O registro de lançamentos não atualizará nem invalidará diretamente registros de consolidação. O caso de uso responsável pelo registro de um lançamento deve persistir o lançamento e encerrar sua responsabilidade sem depender do serviço ou repositório de consolidação.

A necessidade de reconsolidação será detectada pelo fluxo responsável pela consulta das datas que necessitam consolidação.

> **Atualizado pelo [ADR-006](ADR-006-Decisoes-de-Implementacao-e-Consistencia.md):** a estratégia original abaixo, baseada em comparar `Lancamento.CriadoEm` com `ConsolidacaoDiaria.AtualizadoEm`, foi revogada por ser suscetível a uma race condition (um lançamento inserido durante o processamento de uma consolidação poderia não ser detectado). A estratégia vigente utiliza um watermark pelo Id do lançamento: uma data necessita consolidação quando não possui `ConsolidacaoDiaria` ou quando existe lançamento daquela data com Id maior que `ConsolidacaoDiaria.UltimoLancamentoIdConsolidado`. Não existe mais status de erro persistido; uma consolidação falha não é persistida, mantendo o último consolidado válido, se existir. Ver ADR-006 para o modelo completo.

#### Exemplo conceitual (histórico — estratégia original revogada)

```
ConsolidacaoDiaria:
Data = 05/08
Status = Consolidado
AtualizadoEm = 06/08 01:00

Lancamento (registrado posteriormente):
Data = 05/08
CriadoEm = 07/08 14:30
```

Nesse cenário, a consolidação persistida continua representando corretamente que houve uma consolidação bem-sucedida anteriormente. Entretanto, a consulta de datas que necessitam consolidação deverá identificar que existe um lançamento referente ao dia 05/08 criado após a última consolidação. Portanto, 05/08 deverá aparecer novamente como necessitando consolidação.

Este exemplo é preservado apenas como registro histórico da motivação original; a mecânica exata (comparação de timestamps) não deve ser implementada — ver o exemplo equivalente por watermark de Id no [ADR-006](ADR-006-Decisoes-de-Implementacao-e-Consistencia.md).

## Motivação

### Persistência

- SQLite não exige servidor de banco de dados externo.
- O banco pode ser armazenado em arquivo.
- Reduz os pré-requisitos necessários para executar o projeto.
- É suficiente para o escopo deste desafio.
- Dapper fornece uma camada leve de acesso a dados.
- Mantém o SQL explícito.
- Evita introduzir infraestrutura adicional desnecessária.

### Estratégia de reconsolidação

Essa estratégia foi escolhida porque:

- preserva o desacoplamento entre registro de lançamentos e consolidação;
- uma falha ou indisponibilidade da consolidação não interfere no registro de lançamentos;
- evita que o fluxo de registro precise conhecer `IConsolidacaoRepository`;
- evita transação coordenando lançamento e consolidação;
- evita mensageria sem necessidade;
- evita Domain Events sem necessidade;
- evita Scheduler ou Cron Job sem necessidade;
- não exige estado adicional apenas para controlar reconsolidação;
- utiliza um watermark (Id do lançamento) que já possui utilidade própria no modelo, sem depender de comparação de timestamps (ver [ADR-006](ADR-006-Decisoes-de-Implementacao-e-Consistencia.md)).

## Consequências

- A persistência de um lançamento é independente da consolidação: falhas, indisponibilidade ou necessidade de reprocessamento da consolidação não impedem o registro de novos lançamentos.
- A informação de que uma consolidação está desatualizada é derivada no momento da consulta, em vez de ser materializada imediatamente no banco, tornando a consulta de datas que necessitam consolidação um pouco mais elaborada. Esse custo foi considerado aceitável em troca de menor acoplamento e maior independência entre o fluxo de lançamentos e o fluxo de consolidação.
- SQLite e Dapper trazem vantagens de simplicidade e baixo número de pré-requisitos, mas com limitações de escala e concorrência frente a bancos relacionais de ambientes distribuídos, e exigem gerenciamento explícito do SQL sem os recursos automáticos de um ORM completo.
- O uso de script SQL simples, sem framework de migrations, é suficiente para o tamanho atual do schema, mas não fornece histórico e evolução de schema equivalentes a uma ferramenta de migrations.
