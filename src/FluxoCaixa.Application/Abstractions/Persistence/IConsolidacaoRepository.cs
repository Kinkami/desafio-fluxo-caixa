using FluxoCaixa.Domain.Entities;

namespace FluxoCaixa.Application.Abstractions.Persistence;

public interface IConsolidacaoRepository
{
    Task<ConsolidacaoDiaria?> ObterPorDataAsync(DateOnly data, CancellationToken cancellationToken);

    /// <summary>
    /// Persiste a consolidação de forma atômica, protegendo o watermark contra regressão: se já
    /// existir uma consolidação com <see cref="ConsolidacaoDiaria.UltimoLancamentoIdConsolidado"/>
    /// maior para a mesma Data, a persistência é ignorada (não é erro). Em qualquer caso, retorna
    /// a consolidação vigente após a operação.
    /// </summary>
    Task<ConsolidacaoDiaria> SalvarSeMaisRecenteAsync(ConsolidacaoDiaria consolidacao, CancellationToken cancellationToken);

    /// <summary>
    /// Lista, em ordem crescente, as datas anteriores a <paramref name="hoje"/> que possuem
    /// lançamentos e ainda não foram consolidadas com o watermark mais recente.
    /// </summary>
    Task<IReadOnlyList<DateOnly>> ListarDatasPendentesAsync(DateOnly hoje, CancellationToken cancellationToken);
}
