using FluxoCaixa.Application.Abstractions.Persistence;
using FluxoCaixa.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace FluxoCaixa.Application.Lancamentos;

public sealed class LancamentoService
{
    private readonly ILancamentoRepository _lancamentoRepository;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<LancamentoService> _logger;

    public LancamentoService(ILancamentoRepository lancamentoRepository, TimeProvider timeProvider, ILogger<LancamentoService> logger)
    {
        _lancamentoRepository = lancamentoRepository;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<LancamentoResponse> CriarAsync(CriarLancamentoRequest request, CancellationToken cancellationToken)
    {
        var hoje = DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime);
        var criadoEm = _timeProvider.GetUtcNow();

        var lancamento = Lancamento.Criar(request.Data, request.Valor, request.Tipo, hoje, criadoEm);
        var id = await _lancamentoRepository.InserirAsync(lancamento, cancellationToken);

        _logger.LogInformation("Lançamento {LancamentoId} registrado para a data {Data}", id, lancamento.Data);

        return new LancamentoResponse(id, lancamento.Data, lancamento.Valor, lancamento.Tipo, lancamento.CriadoEm);
    }

    public async Task<LancamentoResponse?> ObterPorIdAsync(long id, CancellationToken cancellationToken)
    {
        var lancamento = await _lancamentoRepository.ObterPorIdAsync(id, cancellationToken);
        return lancamento is null ? null : LancamentoResponse.De(lancamento);
    }

    public async Task<IReadOnlyList<LancamentoResponse>> ListarPorDataAsync(DateOnly data, CancellationToken cancellationToken)
    {
        var lancamentos = await _lancamentoRepository.ListarPorDataAsync(data, cancellationToken);
        return lancamentos.Select(LancamentoResponse.De).ToList();
    }
}
