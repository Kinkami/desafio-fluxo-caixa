# Requisitos

## Requisitos funcionais

- Registrar lançamentos financeiros.
- Permitir lançamentos de crédito.
- Permitir lançamentos de débito.
- Fornecer consolidação diária de saldo.

## Requisitos técnicos obrigatórios

- Linguagem C#.
- Testes automatizados.
- Aplicação de boas práticas de engenharia de software.
- README com instruções de execução.
- Código disponibilizado em repositório público no GitHub ao final.

## Requisitos opcionais

- Diagrama da solução.
- Processamento assíncrono, filas ou mensageria.
- Containers.

## Requisitos não funcionais

- O sistema de lançamentos deve continuar funcionando caso a consolidação esteja indisponível ou falhe.
- O sistema de consolidação deve considerar cenário de pico de aproximadamente 50 chamadas por segundo.
- O desafio admite perda máxima de 5% das requisições no cenário descrito.

## Premissas atuais

- Existe um único contexto de fluxo de caixa.
- Um lançamento possui valor, data e tipo.
- Tipos inicialmente existentes: Crédito e Débito.
- Valores devem ser maiores que zero.
- O saldo diário é calculado a partir de créditos menos débitos da mesma data.
- Não serão implementadas alteração ou exclusão de lançamentos enquanto isso não for exigido.
- Autenticação, autorização, interface web, multiempresa, dashboards e relatórios complexos estão fora do escopo atual.
- Lançamentos com data futura não são permitidos; a data do lançamento deve ser menor ou igual à data atual (ver [ADR-004](adr/ADR-004-Contratos-HTTP.md)).
- Não é permitida consolidação do dia atual (D0) nem de data futura; apenas datas até D-1 são elegíveis para consolidação (ver [ADR-004](adr/ADR-004-Contratos-HTTP.md)).
- Os testes automatizados devem fornecer evidências objetivas de que as premissas funcionais e arquiteturais da solução são atendidas, incluindo o cenário de pico de ~50 requisições por segundo (ver [ADR-005](adr/ADR-005-Estrategia-de-Testes.md)).