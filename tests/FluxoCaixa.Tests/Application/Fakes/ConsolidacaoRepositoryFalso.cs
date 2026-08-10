using FluxoCaixa.Application.Abstractions.Persistence;
using FluxoCaixa.Domain.Entities;

namespace FluxoCaixa.Tests.Application.Fakes;

/// <summary>
/// Implementação em memória de IConsolidacaoRepository para testes de Application, reproduzindo
/// a proteção de watermark não regressivo do upsert real, sem biblioteca de mocking.
/// </summary>
public sealed class ConsolidacaoRepositoryFalso(LancamentoRepositoryFalso lancamentoRepositorio) : IConsolidacaoRepository
{
    private readonly Dictionary<DateOnly, ConsolidacaoDiaria> _consolidacoes = [];

    /// <summary>
    /// Permite simular falha de infraestrutura em <see cref="SalvarSeMaisRecenteAsync"/> sem
    /// alterar o estado já persistido, para comprovar que o consolidado anterior é preservado.
    /// </summary>
    public bool DeveFalharAoSalvar { get; set; }

    public Task<ConsolidacaoDiaria?> ObterPorDataAsync(DateOnly data, CancellationToken cancellationToken) =>
        Task.FromResult(_consolidacoes.GetValueOrDefault(data));

    public Task<ConsolidacaoDiaria> SalvarSeMaisRecenteAsync(ConsolidacaoDiaria consolidacao, CancellationToken cancellationToken)
    {
        if (DeveFalharAoSalvar)
        {
            throw new InvalidOperationException("Falha simulada de infraestrutura ao persistir a consolidação.");
        }

        if (_consolidacoes.TryGetValue(consolidacao.Data, out var atual)
            && consolidacao.UltimoLancamentoIdConsolidado < atual.UltimoLancamentoIdConsolidado)
        {
            return Task.FromResult(atual);
        }

        _consolidacoes[consolidacao.Data] = consolidacao;
        return Task.FromResult(consolidacao);
    }

    public Task<IReadOnlyList<DateOnly>> ListarDatasPendentesAsync(DateOnly hoje, CancellationToken cancellationToken)
    {
        var datas = lancamentoRepositorio.Todos
            .Where(l => l.Data < hoje)
            .GroupBy(l => l.Data)
            .Where(g =>
            {
                var maxId = g.Max(l => l.Id);
                return !_consolidacoes.TryGetValue(g.Key, out var atual) || maxId > atual.UltimoLancamentoIdConsolidado;
            })
            .Select(g => g.Key)
            .OrderBy(d => d)
            .ToList();

        return Task.FromResult<IReadOnlyList<DateOnly>>(datas);
    }
}
