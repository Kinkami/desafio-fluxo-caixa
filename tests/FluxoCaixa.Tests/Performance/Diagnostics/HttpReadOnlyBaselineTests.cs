using System.Net;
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
/// DIAGNÓSTICO — NÃO valida o requisito não funcional de performance (isso é feito em
/// <see cref="ConsolidacaoPerformanceTests"/>). Mede isoladamente o custo do caminho de LEITURA
/// (GET /api/consolidacoes/{data}: HTTP → Controller → Application → Dapper → SQLite), sem
/// nenhuma escrita dentro da janela medida, para comparar contra o custo do POST de consolidação
/// e ajudar a localizar onde a degradação observada no baseline está concentrada.
/// </summary>
[Trait("Category", "Performance")]
[Trait("Diagnostico", "true")]
public class HttpReadOnlyBaselineTests
{
    private const int QuantidadeRequisicoes = 50;

    private static readonly DateTimeOffset InstanteAtual = new(2026, 8, 10, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Hoje = new(2026, 8, 10);

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly ITestOutputHelper _output;

    public HttpReadOnlyBaselineTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public async Task Baseline_GET_mesma_data_50_concorrentes()
    {
        using var factory = new FluxoCaixaApiFactory { TimeProvider = new TimeProviderFalso(InstanteAtual) };
        using var client = factory.CreateClient();

        var data = Hoje.AddDays(-1);

        // Preparação fora da janela medida: a consolidação é escrita antes, não durante.
        await CriarLancamentoAsync(client, data, 1000m, TipoLancamento.Credito);
        await ConsolidarAsync(client, data);

        var operacoes = Enumerable.Range(0, QuantidadeRequisicoes)
            .Select(_ => (Func<Task<HttpStatusCode>>)(async () =>
            {
                using var response = await client.GetAsync($"/api/consolidacoes/{data:yyyy-MM-dd}");
                return response.StatusCode;
            }))
            .ToList();

        var (amostras, tempoTotal) = await ExecutorDiagnostico.ExecutarAsync(operacoes);
        var resultado = ResultadoDesempenho.Calcular("GET read-only — mesma data", 1, amostras, tempoTotal);

        ImpressaoDiagnostico.Imprimir(_output, resultado);

        Assert.Equal(QuantidadeRequisicoes, resultado.TotalRequisicoes);
    }

    [Fact]
    public async Task Baseline_GET_datas_diferentes_50_concorrentes()
    {
        using var factory = new FluxoCaixaApiFactory { TimeProvider = new TimeProviderFalso(InstanteAtual) };
        using var client = factory.CreateClient();

        var datas = Enumerable.Range(2, QuantidadeRequisicoes).Select(offset => Hoje.AddDays(-offset)).ToList();

        // Preparação fora da janela medida.
        foreach (var data in datas)
        {
            await CriarLancamentoAsync(client, data, 100m, TipoLancamento.Credito);
            await ConsolidarAsync(client, data);
        }

        var operacoes = datas
            .Select(data => (Func<Task<HttpStatusCode>>)(async () =>
            {
                using var response = await client.GetAsync($"/api/consolidacoes/{data:yyyy-MM-dd}");
                return response.StatusCode;
            }))
            .ToList();

        var (amostras, tempoTotal) = await ExecutorDiagnostico.ExecutarAsync(operacoes);
        var resultado = ResultadoDesempenho.Calcular("GET read-only — datas diferentes", 1, amostras, tempoTotal);

        ImpressaoDiagnostico.Imprimir(_output, resultado);

        Assert.Equal(QuantidadeRequisicoes, resultado.TotalRequisicoes);
    }

    private static async Task CriarLancamentoAsync(HttpClient client, DateOnly data, decimal valor, TipoLancamento tipo)
    {
        var request = new CriarLancamentoRequest(data, valor, tipo);
        var response = await client.PostAsJsonAsync("/api/lancamentos", request, JsonOptions);
        response.EnsureSuccessStatusCode();
    }

    private static async Task ConsolidarAsync(HttpClient client, DateOnly data)
    {
        var response = await client.PostAsync($"/api/consolidacoes/{data:yyyy-MM-dd}", content: null);
        response.EnsureSuccessStatusCode();
    }
}
