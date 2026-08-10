# Trade-offs

> Documento em construção.

## Persistência (ver [ADR-002](adr/ADR-002-Persistencia.md) e [ADR-006](adr/ADR-006-Decisoes-de-Implementacao-e-Consistencia.md))

### SQLite

Vantagens:

- setup simples;
- ausência de servidor externo;
- portabilidade;
- baixo número de pré-requisitos;
- suficiente para demonstração e execução local.

Limitações:

- não representa necessariamente a escolha de banco para um cenário real de alta escala;
- possui características de concorrência diferentes de bancos relacionais utilizados em ambientes distribuídos.

### Dapper

Vantagens:

- pequena camada de abstração;
- SQL explícito;
- baixo overhead;
- pouca configuração.

Limitações:

- exige gerenciamento explícito do SQL;
- não oferece automaticamente recursos como tracking e migrations presentes em ORMs completos.

### Script SQL

Vantagens:

- simples;
- explícito;
- suficiente para o tamanho atual do schema.

Limitações:

- não fornece histórico e evolução de schema equivalentes a uma ferramenta de migrations.

### Reconsolidação de lançamentos retroativos

A informação de que uma consolidação está desatualizada será derivada no momento da consulta, comparando o Id dos lançamentos com o watermark `UltimoLancamentoIdConsolidado`, em vez de ser materializada imediatamente no banco. Isso torna a consulta de datas que necessitam consolidação um pouco mais elaborada.

Esse custo foi considerado aceitável em troca de menor acoplamento e maior independência entre o fluxo de lançamentos e o fluxo de consolidação. A estratégia por watermark de Id (ver [ADR-006](adr/ADR-006-Decisoes-de-Implementacao-e-Consistencia.md)) substitui a estratégia original por comparação de timestamps, eliminando uma race condition possível entre a leitura da consolidação e a inserção concorrente de um lançamento.

## Camada Application (ver [ADR-003](adr/ADR-003-Camada-Application.md))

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

## Contratos HTTP (ver [ADR-004](adr/ADR-004-Contratos-HTTP.md))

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

## Estratégia de Testes (ver [ADR-005](adr/ADR-005-Estrategia-de-Testes.md))

### Projeto único de testes, sem Moq/FluentAssertions

Vantagens:

- menos dependências;
- testes simples de escrever e ler;
- Fakes explícitos tornam o comportamento das dependências visível.

Limitação:

- Fakes podem exigir mais código manual do que um mock configurável dinamicamente.

### Teste de desempenho separado dos testes funcionais

Vantagens:

- mantém a suíte funcional rápida e determinística;
- fornece evidência reproduzível do cenário de ~50 req/s;
- resultado interpretável isoladamente.

Limitação:

- não é benchmark científico nem garantia de capacidade em ambiente produtivo, apenas verificação reproduzível local.

## Decisões de Implementação e Consistência (ver [ADR-006](adr/ADR-006-Decisoes-de-Implementacao-e-Consistencia.md))

### Watermark por Id em vez de comparação temporal

Vantagens:

- elimina a race condition entre inserção de lançamento e processamento de consolidação;
- Id é monotônico e gerado atomicamente pelo SQLite;
- comparação simples, sem ambiguidade de fuso ou precisão de timestamp.

Limitação:

- exige capturar o maior Id efetivamente considerado em cada consolidação e propagá-lo de forma consistente com os totais calculados.

### Consolidação somente de sucesso (sem StatusConsolidacao)

Vantagens:

- modelo mais simples;
- ausência de registros que representam apenas tentativas;
- nenhuma ambiguidade entre "nunca consolidado" e "consolidado com erro".

Limitação:

- falhas não ficam persistidas para auditoria — dependem do logging via `ILogger<T>`.

### ConsolidacaoDiaria sem Id artificial

Vantagens:

- Data já é identificador natural e único;
- evita chave redundante.

Limitação:

- operações de persistência (upsert) devem ser feitas por Data em vez de por Id.

### Valores monetários em centavos

Vantagens:

- representação exata na persistência;
- evita ponto flutuante;
- simples para valores com duas casas decimais.

Limitações:

- exige conversão na Infrastructure;
- assume precisão monetária de duas casas decimais para o domínio atual.

### TimeProvider

Vantagens:

- testes determinísticos;
- recurso nativo da plataforma;
- centraliza dependência temporal.

Limitação:

- adiciona uma dependência explícita de relógio aos casos de uso que dependem do tempo.

### Pendência derivada

Vantagens:

- evita estado redundante;
- evita atualização da consolidação durante registro de lançamento;
- preserva independência entre os fluxos.

Limitação:

- consulta de datas pendentes possui lógica adicional.

### Upsert com watermark não regressivo

Vantagens:

- operação atômica;
- reduz janela de concorrência;
- impede que uma consolidação obsoleta sobrescreva uma mais recente;
- aproveita recurso do mecanismo de persistência.

Limitação:

- parte da estratégia é específica da tecnologia de banco escolhida.

### Consolidações independentes por data

Vantagens:

- dias podem ser processados isoladamente;
- reconsolidação de um dia não exige processamento de outros;
- menor acoplamento temporal;
- concorrência entre datas diferentes é naturalmente simplificada.

Limitação:

- a consolidação não representa posição financeira acumulada.

### Validação monetária como invariante do Domain

Vantagens:

- `Lancamento` nunca existe em estado inválido, independentemente de quem o cria;
- regra testável isoladamente, sem precisar de HTTP.

Limitação:

- nenhuma relevante identificada para o escopo atual.

### TimeProvider na Application, não no Domain

Vantagens:

- Domain permanece livre de abstrações de plataforma/DI;
- testes de Domain usam valores diretos, sem precisar simular relógio.

Limitação:

- a Application precisa lembrar de consultar o `TimeProvider` e repassar os valores corretos em cada caso de uso dependente de tempo.

### Provider Microsoft.Data.Sqlite

Vantagens:

- integração natural com o ecossistema .NET;
- atende ao que o Dapper precisa;
- reduz ambiguidade de escolha durante a implementação.

Limitação:

- nenhuma relevante identificada para o escopo atual.