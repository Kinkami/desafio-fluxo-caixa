# Backlog

> Documento em construção.

## Testes (ver [ADR-005](adr/ADR-005-Estrategia-de-Testes.md))

- Testes de Domain: `LancamentoTests`, `ConsolidacaoDiariaTests`.
- Testes de Application: `LancamentoServiceTests`, `ConsolidacaoServiceTests`, incluindo teste explícito da reconsolidação retroativa.
- Testes de Integration: `LancamentosEndpointsTests`, `ConsolidacoesEndpointsTests`.
- Teste de Performance: `ConsolidacaoPerformanceTests`, cobrindo o cenário de ~50 requisições por segundo.
- Documentação no README sobre níveis de teste, como executá-los e limitações do teste de desempenho.