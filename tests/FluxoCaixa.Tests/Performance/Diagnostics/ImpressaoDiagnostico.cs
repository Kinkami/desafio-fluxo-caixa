using Xunit.Abstractions;

namespace FluxoCaixa.Tests.Performance.Diagnostics;

/// <summary>
/// Formatação de saída compartilhada pelos testes de diagnóstico, para manter o mesmo formato de
/// leitura dos testes que validam o requisito sem duplicar a lógica de impressão em cada arquivo.
/// </summary>
internal static class ImpressaoDiagnostico
{
    public static void Imprimir(ITestOutputHelper output, ResultadoDesempenho r)
    {
        output.WriteLine($"[{r.Cenario}] execução {r.NumeroExecucao}");
        output.WriteLine($"  Requests: {r.TotalRequisicoes}  Sucessos: {r.Sucessos}  Falhas: {r.Falhas}");
        output.WriteLine($"  Taxa de sucesso: {r.TaxaSucesso:P0}  Perda: {r.TaxaPerda:P0}");
        output.WriteLine($"  Tempo total: {r.TempoTotal.TotalSeconds:F2} s");
        output.WriteLine($"  Throughput total: {r.ThroughputTotal:F2} req/s  Throughput sucesso: {r.ThroughputSucesso:F2} req/s");
        output.WriteLine($"  Média: {r.LatenciaMedia.TotalMilliseconds:F1} ms  P50: {r.P50.TotalMilliseconds:F1} ms  " +
                          $"P95: {r.P95.TotalMilliseconds:F1} ms  P99: {r.P99.TotalMilliseconds:F1} ms");
        output.WriteLine($"  Mín: {r.LatenciaMinima.TotalMilliseconds:F1} ms  Máx: {r.LatenciaMaxima.TotalMilliseconds:F1} ms");

        if (r.FalhasPorDesfecho.Count > 0)
        {
            output.WriteLine("  Falhas por desfecho:");
            foreach (var (desfecho, quantidade) in r.FalhasPorDesfecho.OrderByDescending(kv => kv.Value))
            {
                output.WriteLine($"    {desfecho}: {quantidade}");
            }
        }

        output.WriteLine(string.Empty);
    }
}
