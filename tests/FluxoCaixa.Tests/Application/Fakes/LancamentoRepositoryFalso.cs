using FluxoCaixa.Application.Abstractions.Persistence;
using FluxoCaixa.Domain.Entities;

namespace FluxoCaixa.Tests.Application.Fakes;

/// <summary>
/// Implementação em memória de ILancamentoRepository para testes de Application, sem biblioteca de mocking.
/// </summary>
public sealed class LancamentoRepositoryFalso : ILancamentoRepository
{
    private readonly List<Lancamento> _lancamentos = [];
    private long _proximoId = 1;

    public Task<long> InserirAsync(Lancamento lancamento, CancellationToken cancellationToken)
    {
        var id = _proximoId++;
        _lancamentos.Add(Lancamento.Reconstruir(id, lancamento.Data, lancamento.Valor, lancamento.Tipo, lancamento.CriadoEm));
        return Task.FromResult(id);
    }

    public Task<Lancamento?> ObterPorIdAsync(long id, CancellationToken cancellationToken) =>
        Task.FromResult(_lancamentos.FirstOrDefault(l => l.Id == id));

    public Task<IReadOnlyList<Lancamento>> ListarPorDataAsync(DateOnly data, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Lancamento>>(_lancamentos.Where(l => l.Data == data).ToList());
}
