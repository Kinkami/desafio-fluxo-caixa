using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluxoCaixa.Application.Lancamentos;
using FluxoCaixa.Domain.Enums;
using FluxoCaixa.Tests.Application.Fakes;
using FluxoCaixa.Tests.Integration;
using Xunit.Abstractions;

namespace FluxoCaixa.Tests.Performance.Diagnostics;

/// <summary>
/// DIAGNÓSTICO — NÃO valida o requisito. Reutiliza exatamente o mesmo mecanismo de POST usado
/// pelo teste que valida o requisito (<see cref="DisparadorConcorrente"/>), variando o nível de
/// concorrência (10, 25, 50) para observar em que ponto a degradação começa a se manifestar, em
/// vez de olhar somente o ponto fixo de 50.
/// </summary>
[Trait("Category", "Performance")]
[Trait("Diagnostico", "true")]
public class ConcurrencyRampTests
{
    private static readonly int[] NiveisConcorrencia = [10, 25, 50];
    private const int QuantidadeExecucoesPorNivel = 3;

    private static readonly DateTimeOffset InstanteAtual = new(2026, 8, 10, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Hoje = new(2026, 8, 10);

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly ITestOutputHelper _output;

    public ConcurrencyRampTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public async Task Rampa_mesma_data()
    {
        foreach (var nivel in NiveisConcorrencia)
        {
            for (var execucao = 1; execucao <= QuantidadeExecucoesPorNivel; execucao++)
            {
                using var factory = new FluxoCaixaApiFactory { TimeProvider = new TimeProviderFalso(InstanteAtual) };
                using var client = factory.CreateClient();

                var data = Hoje.AddDays(-1);
                await CriarLancamentoAsync(client, data, 1000m, TipoLancamento.Credito);
                await CriarLancamentoAsync(client, data, 200m, TipoLancamento.Debito);

                var caminhos = Enumerable.Repeat($"/api/consolidacoes/{data:yyyy-MM-dd}", nivel).ToList();

                var (amostras, tempoTotal) = await DisparadorConcorrente.DispararPostsAsync(client, caminhos);
                var resultado = ResultadoDesempenho.Calcular($"RAMPA mesma data — {nivel} concorrentes", execucao, amostras, tempoTotal);

                ImpressaoDiagnostico.Imprimir(_output, resultado);

                Assert.Equal(nivel, resultado.TotalRequisicoes);
            }
        }
    }

    [Fact]
    public async Task Rampa_datas_diferentes()
    {
        foreach (var nivel in NiveisConcorrencia)
        {
            for (var execucao = 1; execucao <= QuantidadeExecucoesPorNivel; execucao++)
            {
                using var factory = new FluxoCaixaApiFactory { TimeProvider = new TimeProviderFalso(InstanteAtual) };
                using var client = factory.CreateClient();

                var datas = Enumerable.Range(2, nivel).Select(offset => Hoje.AddDays(-offset)).ToList();
                foreach (var data in datas)
                {
                    await CriarLancamentoAsync(client, data, 100m, TipoLancamento.Credito);
                }

                var caminhos = datas.Select(data => $"/api/consolidacoes/{data:yyyy-MM-dd}").ToList();

                var (amostras, tempoTotal) = await DisparadorConcorrente.DispararPostsAsync(client, caminhos);
                var resultado = ResultadoDesempenho.Calcular($"RAMPA datas diferentes — {nivel} concorrentes", execucao, amostras, tempoTotal);

                ImpressaoDiagnostico.Imprimir(_output, resultado);

                Assert.Equal(nivel, resultado.TotalRequisicoes);
            }
        }
    }

    private static async Task CriarLancamentoAsync(HttpClient client, DateOnly data, decimal valor, TipoLancamento tipo)
    {
        var request = new CriarLancamentoRequest(data, valor, tipo);
        var response = await client.PostAsJsonAsync("/api/lancamentos", request, JsonOptions);
        response.EnsureSuccessStatusCode();
    }
}
