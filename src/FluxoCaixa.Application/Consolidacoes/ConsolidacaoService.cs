using FluxoCaixa.Application.Abstractions.Persistence;
using FluxoCaixa.Domain.Entities;
using FluxoCaixa.Domain.Exceptions;
using Microsoft.Extensions.Logging;

namespace FluxoCaixa.Application.Consolidacoes;

public sealed class ConsolidacaoService
{
    private readonly ILancamentoRepository _lancamentoRepository;
    private readonly IConsolidacaoRepository _consolidacaoRepository;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ConsolidacaoService> _logger;

    public ConsolidacaoService(
        ILancamentoRepository lancamentoRepository,
        IConsolidacaoRepository consolidacaoRepository,
        TimeProvider timeProvider,
        ILogger<ConsolidacaoService> logger)
    {
        _lancamentoRepository = lancamentoRepository;
        _consolidacaoRepository = consolidacaoRepository;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<IReadOnlyList<DateOnly>> ListarDatasPendentesAsync(CancellationToken cancellationToken)
    {
        var hoje = ObterHoje();
        return await _consolidacaoRepository.ListarDatasPendentesAsync(hoje, cancellationToken);
    }

    public async Task<ConsolidacaoResponse> ConsolidarAsync(DateOnly data, CancellationToken cancellationToken)
    {
        _logger.LogInformation("Iniciando consolidação da data {Data}.", data);

        var hoje = ObterHoje();
        var resumo = await _lancamentoRepository.ObterResumoDiarioAsync(data, cancellationToken);

        if (!resumo.PossuiLancamentos)
        {
            _logger.LogWarning("Consolidação da data {Data} rejeitada: não há lançamentos para essa data.", data);
            throw new DomainException("Não é possível consolidar uma data sem lançamentos.");
        }

        var consolidadoEm = _timeProvider.GetUtcNow();

        ConsolidacaoDiaria novaConsolidacao;
        try
        {
            novaConsolidacao = ConsolidacaoDiaria.Criar(
                data,
                resumo.TotalCreditos,
                resumo.TotalDebitos,
                resumo.UltimoLancamentoId,
                hoje,
                consolidadoEm);
        }
        catch (DomainException)
        {
            _logger.LogWarning("Consolidação da data {Data} rejeitada por violar regra de negócio.", data);
            throw;
        }

        ConsolidacaoDiaria vigente;
        try
        {
            vigente = await _consolidacaoRepository.SalvarSeMaisRecenteAsync(novaConsolidacao, cancellationToken);
        }
        catch (Exception ex)
        {
            // A consolidação válida anterior (se existir) não é afetada: o upsert é atômico e
            // nunca substitui o registro existente por um estado inválido ou de erro.
            _logger.LogError(ex, "Falha ao persistir a consolidação da data {Data}.", data);
            throw;
        }

        _logger.LogInformation(
            "Consolidação da data {Data} concluída. Watermark vigente: {Watermark}.",
            data,
            vigente.UltimoLancamentoIdConsolidado);

        return ConsolidacaoResponse.De(vigente);
    }

    public async Task<ConsolidacaoResponse?> ObterPorDataAsync(DateOnly data, CancellationToken cancellationToken)
    {
        var consolidacao = await _consolidacaoRepository.ObterPorDataAsync(data, cancellationToken);
        return consolidacao is null ? null : ConsolidacaoResponse.De(consolidacao);
    }

    private DateOnly ObterHoje() => DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime);
}
