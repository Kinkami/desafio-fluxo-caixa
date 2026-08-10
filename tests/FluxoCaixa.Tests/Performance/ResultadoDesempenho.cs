namespace FluxoCaixa.Tests.Performance;

/// <summary>
/// Agregação de uma execução do experimento de desempenho: contagens, taxas, throughput e
/// percentis de latência calculados por ordenação simples (sem biblioteca externa). Não é um
/// benchmark científico — apenas uma caracterização local e reproduzível do comportamento atual.
/// </summary>
public sealed class ResultadoDesempenho
{
    public required string Cenario { get; init; }
    public required int NumeroExecucao { get; init; }
    public required int TotalRequisicoes { get; init; }
    public required int Sucessos { get; init; }
    public required TimeSpan TempoTotal { get; init; }
    public required IReadOnlyDictionary<string, int> FalhasPorDesfecho { get; init; }
    public required TimeSpan LatenciaMedia { get; init; }
    public required TimeSpan P50 { get; init; }
    public required TimeSpan P95 { get; init; }
    public required TimeSpan P99 { get; init; }
    public required TimeSpan LatenciaMinima { get; init; }
    public required TimeSpan LatenciaMaxima { get; init; }

    public int Falhas => TotalRequisicoes - Sucessos;

    public decimal TaxaSucesso => TotalRequisicoes == 0 ? 0m : (decimal)Sucessos / TotalRequisicoes;

    public decimal TaxaPerda => 1m - TaxaSucesso;

    public double ThroughputTotal => TotalRequisicoes / TempoTotal.TotalSeconds;

    public double ThroughputSucesso => Sucessos / TempoTotal.TotalSeconds;

    /// <summary>
    /// Requisito do desafio: perda máxima de 5% em 50 chamadas (equivalente a no máximo 2 falhas).
    /// </summary>
    public bool AtendeuPerdaMaxima => TaxaPerda <= 0.05m;

    public bool AtingiuCinquentaReqPorSegundo => ThroughputTotal >= 50d;

    public static ResultadoDesempenho Calcular(string cenario, int numeroExecucao, IReadOnlyList<AmostraRequisicao> amostras, TimeSpan tempoTotal)
    {
        var duracoesOrdenadas = amostras.Select(a => a.Duracao).OrderBy(d => d).ToList();
        var sucessos = amostras.Count(a => a.Sucesso);

        var falhasPorDesfecho = amostras
            .Where(a => !a.Sucesso)
            .GroupBy(a => a.Desfecho)
            .ToDictionary(g => g.Key, g => g.Count());

        return new ResultadoDesempenho
        {
            Cenario = cenario,
            NumeroExecucao = numeroExecucao,
            TotalRequisicoes = amostras.Count,
            Sucessos = sucessos,
            TempoTotal = tempoTotal,
            FalhasPorDesfecho = falhasPorDesfecho,
            LatenciaMedia = MediaDe(duracoesOrdenadas),
            P50 = PercentilDe(duracoesOrdenadas, 0.50),
            P95 = PercentilDe(duracoesOrdenadas, 0.95),
            P99 = PercentilDe(duracoesOrdenadas, 0.99),
            LatenciaMinima = duracoesOrdenadas.Count > 0 ? duracoesOrdenadas[0] : TimeSpan.Zero,
            LatenciaMaxima = duracoesOrdenadas.Count > 0 ? duracoesOrdenadas[^1] : TimeSpan.Zero
        };
    }

    private static TimeSpan MediaDe(IReadOnlyList<TimeSpan> duracoesOrdenadas)
    {
        if (duracoesOrdenadas.Count == 0)
        {
            return TimeSpan.Zero;
        }

        var mediaTicks = duracoesOrdenadas.Average(d => d.Ticks);
        return TimeSpan.FromTicks((long)mediaTicks);
    }

    /// <summary>
    /// Percentil por ordenação simples (nearest-rank): assume a lista já ordenada de forma
    /// ascendente.
    /// </summary>
    private static TimeSpan PercentilDe(IReadOnlyList<TimeSpan> duracoesOrdenadas, double percentil)
    {
        if (duracoesOrdenadas.Count == 0)
        {
            return TimeSpan.Zero;
        }

        var indice = (int)Math.Ceiling(percentil * duracoesOrdenadas.Count) - 1;
        indice = Math.Clamp(indice, 0, duracoesOrdenadas.Count - 1);

        return duracoesOrdenadas[indice];
    }
}
