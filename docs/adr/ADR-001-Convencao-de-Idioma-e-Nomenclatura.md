# ADR-001: Convenção de idioma e nomenclatura

## Contexto

O domínio do desafio é descrito em português, enquanto o ecossistema .NET utiliza diversos termos técnicos consolidados em inglês.

## Decisão

Conceitos específicos do negócio utilizarão português.
Termos técnicos e arquiteturais consolidados permanecerão em inglês.

### Exemplos

Lancamento, ConsolidacaoDiaria e TipoLancamento permanecem em português.
Controller, Repository, Domain, Application e Infrastructure permanecem em inglês.

## Motivação

Manter o código semanticamente alinhado ao domínio sem traduzir artificialmente conceitos técnicos amplamente utilizados na plataforma.

## Consequências

- Maior clareza do domínio para leitores de língua portuguesa.
- Preservação das convenções naturais do ecossistema .NET.
- Código propositalmente misto apenas na fronteira entre negócio e termos técnicos.