# Roadmap

> Documento em construção.

## Testes (ver [ADR-005](adr/ADR-005-Estrategia-de-Testes.md))

- Implementar testes de Domain e Application.
- Implementar testes de Integration (`Api` e `Persistence`) com `WebApplicationFactory` e SQLite real de teste.
- Implementar teste de reconsolidação retroativa por watermark de Id como documentação executável.
- Implementar, em `Integration/Persistence`, os testes de upsert atômico, watermark não regressivo, concorrência entre consolidações da mesma data, leitura consistente de totais + watermark e conversão decimal ↔ centavos.
- Implementar teste de desempenho/concorrência para o cenário de ~50 requisições por segundo.
- Implementar o mecanismo de concorrência para consolidação simultânea de uma mesma data: Data como chave natural, upsert atômico e proteção contra regressão do watermark (`UltimoLancamentoIdConsolidado`). Esta é uma decisão fechada pelo [ADR-006](adr/ADR-006-Decisoes-de-Implementacao-e-Consistencia.md), obrigatória independentemente do resultado do teste de desempenho — os testes comprovam o comportamento, não decidem se ele existe.
- Documentar no README os níveis de teste, execução e limitações do teste de desempenho.