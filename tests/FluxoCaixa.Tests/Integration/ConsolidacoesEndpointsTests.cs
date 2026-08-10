using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluxoCaixa.Application.Consolidacoes;
using FluxoCaixa.Application.Lancamentos;
using FluxoCaixa.Domain.Enums;
using FluxoCaixa.Tests.Application.Fakes;

namespace FluxoCaixa.Tests.Integration;

/// <summary>
/// Cada teste utiliza sua própria instância de <see cref="FluxoCaixaApiFactory"/> (e portanto seu
/// próprio arquivo SQLite) com um relógio controlado, garantindo isolamento total e datas
/// determinísticas para os cenários de D0/data futura.
/// </summary>
public class ConsolidacoesEndpointsTests : IDisposable
{
    private static readonly DateTimeOffset InstanteAtual = new(2026, 8, 10, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Hoje = new(2026, 8, 10);
    private static readonly DateOnly Ontem = new(2026, 8, 9);
    private static readonly DateOnly DataFutura = new(2026, 8, 11);

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly FluxoCaixaApiFactory _factory = new() { TimeProvider = new TimeProviderFalso(InstanteAtual) };
    private readonly HttpClient _client;

    public ConsolidacoesEndpointsTests()
    {
        _client = _factory.CreateClient();
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task Get_pendentes_deve_listar_data_com_lancamentos_antes_de_consolidar()
    {
        await CriarLancamentoAsync(Ontem, 100m, TipoLancamento.Credito);

        var pendentes = await ObterPendentesAsync();

        Assert.Contains(Ontem, pendentes);
    }

    [Fact]
    public async Task Post_consolidacao_valida_deve_retornar_200()
    {
        await CriarLancamentoAsync(Ontem, 1000m, TipoLancamento.Credito);
        await CriarLancamentoAsync(Ontem, 200m, TipoLancamento.Debito);

        var response = await _client.PostAsync($"/api/consolidacoes/{Ontem:yyyy-MM-dd}", content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Get_consolidacao_deve_retornar_valores_corretos()
    {
        await CriarLancamentoAsync(Ontem, 1000m, TipoLancamento.Credito);
        await CriarLancamentoAsync(Ontem, 200m, TipoLancamento.Debito);
        await ConsolidarAsync(Ontem);

        var response = await _client.GetAsync($"/api/consolidacoes/{Ontem:yyyy-MM-dd}");
        var body = await response.Content.ReadFromJsonAsync<ConsolidacaoResponse>(JsonOptions);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1000m, body!.TotalCreditos);
        Assert.Equal(200m, body.TotalDebitos);
        Assert.Equal(800m, body.Saldo);
    }

    [Fact]
    public async Task Get_pendentes_apos_consolidar_nao_deve_mais_conter_a_data()
    {
        await CriarLancamentoAsync(Ontem, 100m, TipoLancamento.Credito);
        await ConsolidarAsync(Ontem);

        var pendentes = await ObterPendentesAsync();

        Assert.DoesNotContain(Ontem, pendentes);
    }

    [Fact]
    public async Task Lancamento_retroativo_apos_consolidar_deve_fazer_data_reaparecer_em_pendentes()
    {
        await CriarLancamentoAsync(Ontem, 100m, TipoLancamento.Credito);
        await ConsolidarAsync(Ontem);

        await CriarLancamentoAsync(Ontem, 50m, TipoLancamento.Credito);

        var pendentes = await ObterPendentesAsync();

        Assert.Contains(Ontem, pendentes);
    }

    [Fact]
    public async Task Post_reconsolidacao_deve_atualizar_totais()
    {
        await CriarLancamentoAsync(Ontem, 100m, TipoLancamento.Credito);
        await ConsolidarAsync(Ontem);

        await CriarLancamentoAsync(Ontem, 50m, TipoLancamento.Credito);
        var reconsolidado = await ConsolidarAsync(Ontem);

        Assert.Equal(150m, reconsolidado.TotalCreditos);
    }

    [Fact]
    public async Task Apos_reconsolidacao_data_deve_sair_de_pendentes()
    {
        await CriarLancamentoAsync(Ontem, 100m, TipoLancamento.Credito);
        await ConsolidarAsync(Ontem);
        await CriarLancamentoAsync(Ontem, 50m, TipoLancamento.Credito);

        await ConsolidarAsync(Ontem);
        var pendentes = await ObterPendentesAsync();

        Assert.DoesNotContain(Ontem, pendentes);
    }

    [Fact]
    public async Task Post_D0_deve_retornar_400()
    {
        await CriarLancamentoAsync(Hoje, 100m, TipoLancamento.Credito);

        var response = await _client.PostAsync($"/api/consolidacoes/{Hoje:yyyy-MM-dd}", content: null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Post_data_futura_deve_retornar_400()
    {
        var response = await _client.PostAsync($"/api/consolidacoes/{DataFutura:yyyy-MM-dd}", content: null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Post_data_sem_lancamentos_deve_retornar_400()
    {
        var response = await _client.PostAsync($"/api/consolidacoes/{Ontem:yyyy-MM-dd}", content: null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Get_consolidacao_inexistente_deve_retornar_404()
    {
        var response = await _client.GetAsync($"/api/consolidacoes/{Ontem:yyyy-MM-dd}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Get_consolidacao_de_D0_inexistente_deve_retornar_404_e_nao_400()
    {
        var response = await _client.GetAsync($"/api/consolidacoes/{Hoje:yyyy-MM-dd}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Dias_diferentes_devem_possuir_saldos_independentes()
    {
        var outroDia = Ontem.AddDays(-1);

        await CriarLancamentoAsync(Ontem, 1000m, TipoLancamento.Credito);
        await CriarLancamentoAsync(Ontem, 200m, TipoLancamento.Debito);
        await CriarLancamentoAsync(outroDia, 100m, TipoLancamento.Credito);
        await CriarLancamentoAsync(outroDia, 350m, TipoLancamento.Debito);

        var consolidacaoOntem = await ConsolidarAsync(Ontem);
        var consolidacaoOutroDia = await ConsolidarAsync(outroDia);

        Assert.Equal(800m, consolidacaoOntem.Saldo);
        Assert.Equal(-250m, consolidacaoOutroDia.Saldo);
    }

    [Fact]
    public async Task Debito_maior_que_credito_deve_produzir_saldo_negativo()
    {
        await CriarLancamentoAsync(Ontem, 100m, TipoLancamento.Credito);
        await CriarLancamentoAsync(Ontem, 350m, TipoLancamento.Debito);

        var resultado = await ConsolidarAsync(Ontem);

        Assert.Equal(-250m, resultado.Saldo);
    }

    [Fact]
    public async Task Resposta_nao_deve_expor_ultimo_lancamento_id_consolidado()
    {
        await CriarLancamentoAsync(Ontem, 100m, TipoLancamento.Credito);
        await ConsolidarAsync(Ontem);

        var response = await _client.GetAsync($"/api/consolidacoes/{Ontem:yyyy-MM-dd}");
        var textoJson = await response.Content.ReadAsStringAsync();

        Assert.DoesNotContain("ultimoLancamentoIdConsolidado", textoJson, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Resposta_nao_deve_possuir_campo_status()
    {
        await CriarLancamentoAsync(Ontem, 100m, TipoLancamento.Credito);
        await ConsolidarAsync(Ontem);

        var response = await _client.GetAsync($"/api/consolidacoes/{Ontem:yyyy-MM-dd}");
        var textoJson = await response.Content.ReadAsStringAsync();

        Assert.DoesNotContain("\"status\"", textoJson, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<LancamentoResponse> CriarLancamentoAsync(DateOnly data, decimal valor, TipoLancamento tipo)
    {
        var request = new CriarLancamentoRequest(data, valor, tipo);
        var response = await _client.PostAsJsonAsync("/api/lancamentos", request, JsonOptions);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<LancamentoResponse>(JsonOptions))!;
    }

    private async Task<ConsolidacaoResponse> ConsolidarAsync(DateOnly data)
    {
        var response = await _client.PostAsync($"/api/consolidacoes/{data:yyyy-MM-dd}", content: null);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<ConsolidacaoResponse>(JsonOptions))!;
    }

    private async Task<List<DateOnly>> ObterPendentesAsync()
    {
        var response = await _client.GetAsync("/api/consolidacoes/pendentes");
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<List<DateOnly>>(JsonOptions))!;
    }
}
