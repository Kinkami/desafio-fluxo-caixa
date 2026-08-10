using FluxoCaixa.Domain.Entities;

namespace FluxoCaixa.Application.Abstractions.Persistence;

public interface ILancamentoRepository
{
    Task<long> InserirAsync(Lancamento lancamento, CancellationToken cancellationToken);

    Task<Lancamento?> ObterPorIdAsync(long id, CancellationToken cancellationToken);

    Task<IReadOnlyList<Lancamento>> ListarPorDataAsync(DateOnly data, CancellationToken cancellationToken);

    /// <summary>
    /// Obtém, em uma única consulta de agregação, o resumo consistente dos lançamentos de uma
    /// data (totais e maior Id representam exatamente o mesmo snapshot).
    /// </summary>
    Task<ResumoDiarioLancamentos> ObterResumoDiarioAsync(DateOnly data, CancellationToken cancellationToken);
}
