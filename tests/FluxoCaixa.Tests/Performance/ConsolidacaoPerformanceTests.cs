using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluxoCaixa.Application.Consolidacoes;
using FluxoCaixa.Application.Lancamentos;
using FluxoCaixa.Domain.Enums;
using FluxoCaixa.Tests.Application.Fakes;
using FluxoCaixa.Tests.Integration;
using Xunit.Abstractions;

namespace FluxoCaixa.Tests.Performance;

/// <summary>
/// Validação automatizada e reproduzível do requisito não funcional de desempenho da
/// consolidação: pico de ~50 chamadas em uma janela de aproximadamente 1 segundo, com perda
/// máxima de 5%. Executa contra a aplicação real (HTTP → Controller → Application → Domain →
/// Repository → Dapper → SQLite real).
///
/// Estes testes são caracterização local, reproduzível para o desafio técnico — NÃO são
/// benchmark científico nem garantia de capacidade em produção. O resultado depende do hardware
/// e do ambiente onde forem executados.
/// </summary>
[Trait("Category", "Performance")]
public class ConsolidacaoPerformanceTests
{
    private const int QuantidadeRequisicoes = 50;
    private const int QuantidadeExecucoes = 3;
    private const decimal PerdaMaximaPermitida = 0.05m;

    private static readonly DateTimeOffset InstanteAtual = new(2026, 8, 10, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Hoje = new(2026, 8, 10);
    private static readonly DateOnly DataDeWarmup = Hoje.AddDays(-500);
    private static readonly DateOnly DataCenarioA = Hoje.AddDays(-1);

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly ITestOutputHelper _output;

    public ConsolidacaoPerformanceTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public async Task Cenario_mesma_data_50_requisicoes_concorrentes()
    {
        var resultados = new List<ResultadoDesempenho>();

        for (var execucao = 1; execucao <= QuantidadeExecucoes; execucao++)
        {
            var resultado = await ExecutarCenarioMesmaDataAsync(execucao);
            resultados.Add(resultado);
            ImprimirResultado(resultado);
        }

        ImprimirResumoFinal("MESMA DATA", resultados);

        AssertPerdaMaximaAtendida(resultados);
    }

    [Fact]
    public async Task Cenario_datas_diferentes_50_requisicoes_concorrentes()
    {
        var resultados = new List<ResultadoDesempenho>();

        for (var execucao = 1; execucao <= QuantidadeExecucoes; execucao++)
        {
            var resultado = await ExecutarCenarioDatasDiferentesAsync(execucao);
            resultados.Add(resultado);
            ImprimirResultado(resultado);
        }

        ImprimirResumoFinal("DATAS DIFERENTES", resultados);

        AssertPerdaMaximaAtendida(resultados);
    }

    // ------------------------------------------------------------------
    // Cenário A — mesma data: 50 POSTs concorrentes para a mesma chave natural.
    // ------------------------------------------------------------------
    private async Task<ResultadoDesempenho> ExecutarCenarioMesmaDataAsync(int numeroExecucao)
    {
        using var factory = new FluxoCaixaApiFactory { TimeProvider = new TimeProviderFalso(InstanteAtual) };
        using var client = factory.CreateClient();

        // Preparação (fora da janela medida): warm-up + seed dos lançamentos.
        await AquecerAsync(client);

        await CriarLancamentoAsync(client, DataCenarioA, 1000m, TipoLancamento.Credito);
        await CriarLancamentoAsync(client, DataCenarioA, 200m, TipoLancamento.Debito);
        await CriarLancamentoAsync(client, DataCenarioA, 100m, TipoLancamento.Credito);

        var caminhos = Enumerable.Repeat($"/api/consolidacoes/{DataCenarioA:yyyy-MM-dd}", QuantidadeRequisicoes).ToList();

        // Janela medida.
        var (amostras, tempoTotal) = await DisparadorConcorrente.DispararPostsAsync(client, caminhos);

        var resultado = ResultadoDesempenho.Calcular("MESMA DATA", numeroExecucao, amostras, tempoTotal);

        // Estado funcional após a carga: uma única consolidação, com os totais esperados.
        var consolidacao = await ObterConsolidacaoAsync(client, DataCenarioA);
        if (consolidacao is null)
        {
            throw new InvalidOperationException(
                $"[MESMA DATA / execução {numeroExecucao}] Falha de verificação funcional: nenhuma consolidação encontrada para {DataCenarioA:yyyy-MM-dd} após a carga.");
        }

        if (consolidacao.TotalCreditos != 1100m || consolidacao.TotalDebitos != 200m || consolidacao.Saldo != 900m)
        {
            throw new InvalidOperationException(
                $"[MESMA DATA / execução {numeroExecucao}] Falha de verificação funcional: totais incorretos após a carga " +
                $"(Créditos={consolidacao.TotalCreditos}, Débitos={consolidacao.TotalDebitos}, Saldo={consolidacao.Saldo}).");
        }

        return resultado;
    }

    // ------------------------------------------------------------------
    // Cenário B — datas diferentes: 50 POSTs concorrentes, uma por data, todas independentes.
    // ------------------------------------------------------------------
    private async Task<ResultadoDesempenho> ExecutarCenarioDatasDiferentesAsync(int numeroExecucao)
    {
        using var factory = new FluxoCaixaApiFactory { TimeProvider = new TimeProviderFalso(InstanteAtual) };
        using var client = factory.CreateClient();

        await AquecerAsync(client);

        // Datas distintas de DataCenarioA e de DataDeWarmup, todas anteriores a Hoje.
        var datas = Enumerable.Range(2, QuantidadeRequisicoes).Select(offset => Hoje.AddDays(-offset)).ToList();
        var valoresPorData = new Dictionary<DateOnly, decimal>();

        foreach (var data in datas)
        {
            var valor = 100m + datas.IndexOf(data);
            valoresPorData[data] = valor;
            await CriarLancamentoAsync(client, data, valor, TipoLancamento.Credito);
        }

        var caminhos = datas.Select(data => $"/api/consolidacoes/{data:yyyy-MM-dd}").ToList();

        var (amostras, tempoTotal) = await DisparadorConcorrente.DispararPostsAsync(client, caminhos);

        var resultado = ResultadoDesempenho.Calcular("DATAS DIFERENTES", numeroExecucao, amostras, tempoTotal);

        // Estado funcional após a carga: cada data consolidada corretamente, sem interferência.
        foreach (var data in datas)
        {
            var consolidacao = await ObterConsolidacaoAsync(client, data);
            if (consolidacao is null || consolidacao.TotalCreditos != valoresPorData[data] || consolidacao.Saldo != valoresPorData[data])
            {
                throw new InvalidOperationException(
                    $"[DATAS DIFERENTES / execução {numeroExecucao}] Falha de verificação funcional para {data:yyyy-MM-dd}: " +
                    $"esperado Créditos=Saldo={valoresPorData[data]}, obtido {(consolidacao is null ? "consolidação inexistente" : $"Créditos={consolidacao.TotalCreditos}, Saldo={consolidacao.Saldo}")}.");
            }
        }

        return resultado;
    }

    /// <summary>
    /// Ao menos uma operação HTTP representativa em data exclusiva de warm-up, fora da janela
    /// medida, para absorver custos de primeira execução (pipeline ASP.NET, JIT, connection
    /// factory, Dapper, SQLite).
    /// </summary>
    private static async Task AquecerAsync(HttpClient client)
    {
        await CriarLancamentoAsync(client, DataDeWarmup, 10m, TipoLancamento.Credito);
        var response = await client.PostAsync($"/api/consolidacoes/{DataDeWarmup:yyyy-MM-dd}", content: null);
        response.EnsureSuccessStatusCode();
    }

    private static async Task CriarLancamentoAsync(HttpClient client, DateOnly data, decimal valor, TipoLancamento tipo)
    {
        var request = new CriarLancamentoRequest(data, valor, tipo);
        var response = await client.PostAsJsonAsync("/api/lancamentos", request, JsonOptions);
        response.EnsureSuccessStatusCode();
    }

    private static async Task<ConsolidacaoResponse?> ObterConsolidacaoAsync(HttpClient client, DateOnly data)
    {
        var response = await client.GetAsync($"/api/consolidacoes/{data:yyyy-MM-dd}");
        return response.IsSuccessStatusCode
            ? await response.Content.ReadFromJsonAsync<ConsolidacaoResponse>(JsonOptions)
            : null;
    }

    private void AssertPerdaMaximaAtendida(IReadOnlyList<ResultadoDesempenho> resultados)
    {
        foreach (var resultado in resultados)
        {
            Assert.True(
                resultado.TaxaPerda <= PerdaMaximaPermitida,
                $"Execução {resultado.NumeroExecucao} do cenário {resultado.Cenario} teve perda de " +
                $"{resultado.TaxaPerda:P0} ({resultado.Falhas}/{resultado.TotalRequisicoes}), acima do limite de {PerdaMaximaPermitida:P0}.");
        }
    }

    private void ImprimirResultado(ResultadoDesempenho r)
    {
        _output.WriteLine($"Cenário: {r.Cenario} (execução {r.NumeroExecucao}/{QuantidadeExecucoes})");
        _output.WriteLine($"Requests: {r.TotalRequisicoes}");
        _output.WriteLine($"Sucessos: {r.Sucessos}");
        _output.WriteLine($"Falhas: {r.Falhas}");
        _output.WriteLine($"Taxa de sucesso: {r.TaxaSucesso:P0}");
        _output.WriteLine($"Perda: {r.TaxaPerda:P0}");
        _output.WriteLine($"Tempo total: {r.TempoTotal.TotalSeconds:F2} s");
        _output.WriteLine($"Throughput total: {r.ThroughputTotal:F2} req/s");
        _output.WriteLine($"Throughput sucesso: {r.ThroughputSucesso:F2} req/s");
        _output.WriteLine($"Latência média: {r.LatenciaMedia.TotalMilliseconds:F1} ms");
        _output.WriteLine($"P50: {r.P50.TotalMilliseconds:F1} ms");
        _output.WriteLine($"P95: {r.P95.TotalMilliseconds:F1} ms");
        _output.WriteLine($"P99: {r.P99.TotalMilliseconds:F1} ms");
        _output.WriteLine($"Latência mínima: {r.LatenciaMinima.TotalMilliseconds:F1} ms");
        _output.WriteLine($"Latência máxima: {r.LatenciaMaxima.TotalMilliseconds:F1} ms");
        _output.WriteLine($"Resultado 50 req/s: {(r.AtingiuCinquentaReqPorSegundo ? "ATINGIU" : "NÃO ATINGIU")} 50 REQ/S NO AMBIENTE LOCAL");
        _output.WriteLine($"Resultado perda <= 5%: {(r.AtendeuPerdaMaxima ? "ATENDEU" : "NÃO ATENDEU")}");

        if (r.FalhasPorDesfecho.Count > 0)
        {
            _output.WriteLine("Falhas por desfecho:");
            foreach (var (desfecho, quantidade) in r.FalhasPorDesfecho.OrderByDescending(kv => kv.Value))
            {
                _output.WriteLine($"  {desfecho}: {quantidade}");
            }
        }

        _output.WriteLine(string.Empty);
    }

    private void ImprimirResumoFinal(string cenario, IReadOnlyList<ResultadoDesempenho> resultados)
    {
        var throughputsOrdenados = resultados.Select(r => r.ThroughputTotal).OrderBy(t => t).ToList();
        var mediana = throughputsOrdenados[throughputsOrdenados.Count / 2];
        var piorTaxaSucesso = resultados.Min(r => r.TaxaSucesso);
        var piorP95 = resultados.Max(r => r.P95);

        _output.WriteLine($"=== RESUMO — {cenario} ({resultados.Count} execuções) ===");
        _output.WriteLine($"Mediana de throughput total: {mediana:F2} req/s");
        _output.WriteLine($"Pior taxa de sucesso observada: {piorTaxaSucesso:P0}");
        _output.WriteLine($"Pior P95 observado: {piorP95.TotalMilliseconds:F1} ms");
        _output.WriteLine(string.Empty);
    }
}
