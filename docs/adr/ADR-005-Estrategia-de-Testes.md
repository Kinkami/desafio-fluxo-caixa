# ADR-005: Estratégia de Testes

## Contexto

Os testes automatizados são requisito técnico obrigatório do desafio. Além disso, o projeto acumulou diversas decisões arquiteturais (ADR-002, ADR-003, ADR-004) cujas premissas — independência entre lançamentos e consolidação, reconsolidação retroativa, contratos HTTP, comportamento sob pico de ~50 req/s — precisam ser demonstradas de forma objetiva e reproduzível.

## Decisão

Os testes automatizados não serão tratados apenas como requisito técnico do desafio. A suíte deverá demonstrar objetivamente que as principais premissas funcionais e arquiteturais definidas para a solução são atendidas, funcionando também como documentação executável das decisões tomadas durante o desenvolvimento.

### Objetivos

A estratégia de testes deverá fornecer evidências para os principais requisitos do desafio, especialmente:

- lançamentos de crédito podem ser registrados;
- lançamentos de débito podem ser registrados;
- lançamentos permanecem disponíveis independentemente do funcionamento da consolidação;
- consolidação diária calcula corretamente créditos, débitos e saldo;
- o dia atual permanece aberto e não é consolidado;
- lançamentos retroativos são permitidos;
- lançamento retroativo posterior à consolidação faz com que a data seja novamente identificada como necessitando consolidação;
- uma nova consolidação atualiza corretamente o resultado;
- contratos HTTP definidos no [ADR-004](ADR-004-Contratos-HTTP.md) funcionam conforme especificado;
- a solução possui comportamento adequado no cenário de aproximadamente 50 requisições por segundo citado nos requisitos do desafio.

Não existe objetivo de atingir cobertura de código de 100%. O objetivo é cobrir comportamentos relevantes e fornecer evidências para as premissas da solução.

### Projeto de testes

Será utilizado inicialmente um único projeto: `FluxoCaixa.Tests`.

Organização conceitual:

```
FluxoCaixa.Tests
├── Domain
│   ├── LancamentoTests.cs
│   └── ConsolidacaoDiariaTests.cs
│
├── Application
│   ├── LancamentoServiceTests.cs
│   └── ConsolidacaoServiceTests.cs
│
├── Integration
│   ├── Api
│   │   ├── LancamentosEndpointsTests.cs
│   │   └── ConsolidacoesEndpointsTests.cs
│   │
│   └── Persistence
│       ├── LancamentoRepositoryTests.cs
│       └── ConsolidacaoRepositoryTests.cs
│
└── Performance
    └── ConsolidacaoPerformanceTests.cs
```

Não serão criados múltiplos projetos de testes enquanto o tamanho da solução não justificar essa separação — em particular, não é criado um projeto separado para Infrastructure. Testes que precisam provar comportamento real do SQLite/Dapper (upsert atômico, restrição de unicidade, watermark não regressivo, concorrência entre consolidações da mesma data, leitura consistente de totais + watermark, conversão decimal ↔ centavos, preservação do consolidado válido quando uma nova tentativa falha) ficam em `Integration/Persistence` e utilizam SQLite real de teste. Testes de contrato HTTP ficam em `Integration/Api`. Fakes continuam apropriados apenas para os testes isolados de Application. `Performance` permanece exclusivamente para o cenário de ~50 req/s e não substitui `Integration/Persistence` (ver [ADR-006](ADR-006-Decisoes-de-Implementacao-e-Consistencia.md)).

### Framework

Será utilizado xUnit.

- Não utilizar Moq inicialmente. Para testes de Application, preferir implementações Fake simples das interfaces necessárias quando isso for suficiente.
- Não adicionar FluentAssertions neste momento. Utilizar as assertions fornecidas pelo xUnit enquanto forem suficientes.

### Testes de Domain

Devem validar regras e invariantes do domínio de maneira isolada.

`Lancamento`:

- valor deve ser maior que zero;
- valor com mais de duas casas decimais é rejeitado pelo próprio `Lancamento` (invariante de Domain, sem depender de Controller/HTTP — ver [ADR-006](ADR-006-Decisoes-de-Implementacao-e-Consistencia.md));
- tipo deve ser válido;
- lançamento com dados válidos pode ser criado;
- regras temporais pertencentes ao domínio (ex.: data não pode ser futura) são aplicadas a partir de valores explícitos (`DateOnly hoje`) recebidos pelo Domain, nunca de um `TimeProvider` injetado na entidade.

`ConsolidacaoDiaria`:

- total de créditos é calculado corretamente;
- total de débitos é calculado corretamente;
- saldo corresponde a `TotalCreditos - TotalDebitos`;
- consolidação representa corretamente `UltimoLancamentoIdConsolidado` e `ConsolidadoEm` (sem `StatusConsolidacao`, removido pelo [ADR-006](ADR-006-Decisoes-de-Implementacao-e-Consistencia.md)).

Esses testes devem ser rápidos e não depender de banco de dados ou HTTP.

### Testes de Application

Devem validar os casos de uso e principalmente as decisões arquiteturais relevantes.

`LancamentoService`:

- registra lançamento utilizando `ILancamentoRepository`;
- consulta lançamento por Id;
- consulta lançamentos por data;
- não depende de `IConsolidacaoRepository` para registrar um lançamento;
- consulta `TimeProvider` para obter a data local e rejeita lançamento com data futura, repassando um `DateOnly` explícito ao Domain (`TimeProvider` é controlável em teste, permitindo simular "hoje").

A independência entre lançamento e consolidação é uma propriedade arquitetural importante e deve ser demonstrada pela estrutura e pelos testes.

`ConsolidacaoService`:

- identifica datas ainda não consolidadas (sem `ConsolidacaoDiaria` existente e com lançamentos);
- identifica datas com lançamento cujo Id é maior que `UltimoLancamentoIdConsolidado` da consolidação existente;
- não considera D0 elegível para consolidação;
- não considera datas futuras elegíveis;
- consolida corretamente uma data válida, persistindo `TotalCreditos`, `TotalDebitos`, `Saldo` e `UltimoLancamentoIdConsolidado`;
- não cria consolidação para data sem lançamentos;
- em caso de falha durante a consolidação, não persiste resultado inválido e preserva a consolidação válida anterior, se existir.

### Teste da reconsolidação retroativa

Deverá existir teste explícito demonstrando a estratégia de watermark por Id definida no [ADR-006](ADR-006-Decisoes-de-Implementacao-e-Consistencia.md).

Cenário conceitual:

1. Existem lançamentos para 05/08, com Id máximo 102.
2. 05/08 é consolidado com sucesso; `ConsolidacaoDiaria.UltimoLancamentoIdConsolidado = 102`.
3. Posteriormente é criado outro lançamento com Data = 05/08 e Id = 103.
4. A consulta de datas que necessitam consolidação deve voltar a apresentar 05/08, pois `103 > 102`.
5. Uma nova consolidação deve considerar também o lançamento retroativo, atualizando `UltimoLancamentoIdConsolidado` para 103.
6. Após a nova consolidação, a data não deve mais aparecer como necessitando consolidação enquanto não houver novos lançamentos com Id superior a 103.

Esse teste deverá funcionar como documentação executável da estratégia de reconsolidação por watermark, substituindo qualquer versão anterior baseada em comparação de `CriadoEm`/`AtualizadoEm`.

### Testes de integração

Serão utilizados testes de integração para validar o caminho completo da aplicação, utilizando `WebApplicationFactory`. Os testes deverão utilizar uma instância isolada de SQLite destinada aos testes.

`Integration/Api` deve validar, no mínimo:

- `POST /api/lancamentos` retorna 201 para lançamento válido;
- `GET /api/lancamentos/{id}` retorna o lançamento criado;
- `GET /api/lancamentos?data={data}` retorna os lançamentos esperados;
- `GET /api/lancamentos` sem o parâmetro `data` retorna `400 Bad Request`;
- lançamento inválido produz resposta HTTP adequada;
- `POST /api/consolidacoes/{data}` consolida uma data válida;
- `POST /api/consolidacoes/{data}` para D0, data futura ou data sem lançamentos retorna `400 Bad Request`;
- `GET /api/consolidacoes/{data}` retorna os valores persistidos;
- `GET /api/consolidacoes/{data}` para data sem consolidação — incluindo D0 ou data futura — retorna `404 Not Found` (nunca `400` só pela data);
- `GET /api/consolidacoes/pendentes` identifica corretamente datas pendentes;
- recurso inexistente produz 404 quando aplicável;
- erros de entrada utilizam resposta estruturada conforme decisão de `ProblemDetails`.

`Integration/Persistence` deve validar, contra SQLite real, no mínimo: upsert atômico de `ConsolidacaoDiaria`, restrição de unicidade por Data, watermark não regressivo (`novo.UltimoLancamentoIdConsolidado >= atual.UltimoLancamentoIdConsolidado`), concorrência entre consolidações da mesma data, leitura consistente de totais + watermark a partir do mesmo conjunto de lançamentos, conversão decimal ↔ centavos sem perda de precisão, e preservação do consolidado válido anterior quando uma nova tentativa de consolidação falha.

Os testes de integração devem validar o fluxo: HTTP → Controller → Application → Domain → Repository → Dapper → SQLite.

### Testes afetados pela remoção de StatusConsolidacao e watermark por Id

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
13. Cenário de aproximadamente 50 requisições por segundo → conforme seção abaixo.

Ver [ADR-006](ADR-006-Decisoes-de-Implementacao-e-Consistencia.md).

### Cenário de 50 requisições por segundo

O requisito original menciona cenário de pico de aproximadamente 50 requisições por segundo para o serviço de consolidação. Esse requisito será tratado explicitamente e não apenas mencionado na documentação.

Será criado um teste de desempenho/concorrência separado dos testes funcionais comuns.

Objetivo: fornecer uma evidência reproduzível de que a implementação suporta aproximadamente 50 requisições dentro de uma janela de um segundo no cenário de consolidação definido para o desafio.

O teste deverá:

- executar contra a aplicação real utilizando o caminho HTTP;
- disparar aproximadamente 50 requisições concorrentes;
- medir tempo total;
- contabilizar sucessos e falhas;
- apresentar informações suficientes para avaliar o comportamento observado;
- considerar explicitamente o limite de perda de até 5% mencionado no desafio.

O teste não deverá ser apresentado como benchmark científico ou garantia de capacidade produtiva. Ele representa uma verificação reproduzível da implementação dentro do ambiente local e das condições definidas pelo desafio.

### Concorrência na consolidação

O cenário de requisições concorrentes pode revelar chamadas simultâneas de consolidação para uma mesma data. Chamadas concorrentes para a mesma data não podem gerar registros duplicados, permitir que uma consolidação antiga sobrescreva uma mais nova, nem deixar a aplicação em estado inconsistente — conforme a regra de watermark não regressivo do [ADR-006](ADR-006-Decisoes-de-Implementacao-e-Consistencia.md). Datas diferentes permanecem independentes.

Não introduzir infraestrutura distribuída apenas para atender ao teste. A solução deverá utilizar mecanismos proporcionais ao SQLite e ao escopo da aplicação.

### Separação entre testes funcionais e de desempenho

O teste de aproximadamente 50 requisições por segundo não deve comprometer a execução normal e determinística da suíte de testes funcionais.

- Testes de Domain e Application devem permanecer rápidos.
- Testes de integração validam comportamento integrado.
- Testes de desempenho/concorrência devem permanecer identificáveis separadamente para que seu resultado seja interpretado corretamente.

### Documentação dos testes

O README final deverá explicar:

- quais níveis de teste existem;
- como executar os testes;
- como executar especificamente o cenário de 50 requisições;
- qual requisito cada grupo de testes pretende demonstrar;
- quais são as limitações do teste de desempenho;
- que resultados locais de desempenho não representam garantia de capacidade em ambiente produtivo.

## Motivação

Cada teste relevante deve responder a uma pergunta sobre o comportamento ou a arquitetura da solução. Evitar testes criados apenas para aumentar métricas de cobertura. Os testes devem colaborar diretamente com a demonstração dos requisitos e premissas descritos na documentação do projeto.

## Consequências

- A suíte de testes passa a atuar como documentação executável das decisões registradas nos ADRs 002, 003, 004 e 006.
- O uso de Fakes em vez de Moq e de assertions nativas do xUnit em vez de FluentAssertions reduz dependências, mantendo os testes simples de escrever e ler.
- A separação entre testes funcionais (Domain, Application, Integration) e o teste de desempenho/concorrência evita que a suíte funcional se torne lenta ou não determinística.
- O teste de ~50 requisições por segundo fornece evidência reproduzível local, mas não constitui benchmark científico nem garantia de capacidade em produção.
- A necessidade de tratar concorrência na consolidação de uma mesma data introduz uma responsabilidade adicional na implementação, a ser resolvida com mecanismos proporcionais ao SQLite, sem infraestrutura distribuída.
