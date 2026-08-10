using FluxoCaixa.Domain.Entities;

namespace FluxoCaixa.Application.Consolidacoes;

/// <summary>
/// Não expõe Status (removido do modelo) nem UltimoLancamentoIdConsolidado, que é mecanismo
/// interno de consistência.
/// </summary>
public sealed record ConsolidacaoResponse(DateOnly Data, decimal TotalCreditos, decimal TotalDebitos, decimal Saldo, DateTimeOffset ConsolidadoEm)
{
    public static ConsolidacaoResponse De(ConsolidacaoDiaria consolidacao) =>
        new(consolidacao.Data, consolidacao.TotalCreditos, consolidacao.TotalDebitos, consolidacao.Saldo, consolidacao.ConsolidadoEm);
}
