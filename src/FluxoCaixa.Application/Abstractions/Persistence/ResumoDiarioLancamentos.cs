namespace FluxoCaixa.Application.Abstractions.Persistence;

/// <summary>
/// Snapshot consistente dos lançamentos de uma data, obtido em uma única operação de agregação
/// para uso pela consolidação (totais e watermark devem representar exatamente o mesmo conjunto
/// de lançamentos).
/// </summary>
public sealed record ResumoDiarioLancamentos(decimal TotalCreditos, decimal TotalDebitos, long UltimoLancamentoId, int QuantidadeLancamentos)
{
    public bool PossuiLancamentos => QuantidadeLancamentos > 0;
}
