using FluxoCaixa.Application.Abstractions.Persistence;
using FluxoCaixa.Domain.Entities;
using FluxoCaixa.Domain.Enums;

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

    /// <summary>
    /// Exposto somente para permitir que <see cref="ConsolidacaoRepositoryFalso"/> reproduza,
    /// em memória, o mesmo cruzamento entre lançamentos e consolidações que a Infrastructure real
    /// faz via SQL — não faz parte de ILancamentoRepository.
    /// </summary>
    public IReadOnlyList<Lancamento> Todos => _lancamentos;

    public Task<ResumoDiarioLancamentos> ObterResumoDiarioAsync(DateOnly data, CancellationToken cancellationToken)
    {
        var doDia = _lancamentos.Where(l => l.Data == data).ToList();

        var totalCreditos = doDia.Where(l => l.Tipo == TipoLancamento.Credito).Sum(l => l.Valor);
        var totalDebitos = doDia.Where(l => l.Tipo == TipoLancamento.Debito).Sum(l => l.Valor);
        var ultimoLancamentoId = doDia.Count > 0 ? doDia.Max(l => l.Id) : 0;

        return Task.FromResult(new ResumoDiarioLancamentos(totalCreditos, totalDebitos, ultimoLancamentoId, doDia.Count));
    }
}
