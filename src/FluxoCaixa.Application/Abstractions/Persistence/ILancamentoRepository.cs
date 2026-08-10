using FluxoCaixa.Domain.Entities;

namespace FluxoCaixa.Application.Abstractions.Persistence;

public interface ILancamentoRepository
{
    Task<long> InserirAsync(Lancamento lancamento, CancellationToken cancellationToken);

    Task<Lancamento?> ObterPorIdAsync(long id, CancellationToken cancellationToken);

    Task<IReadOnlyList<Lancamento>> ListarPorDataAsync(DateOnly data, CancellationToken cancellationToken);
}
