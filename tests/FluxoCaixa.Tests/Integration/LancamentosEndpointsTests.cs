using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluxoCaixa.Application.Lancamentos;
using FluxoCaixa.Domain.Enums;

namespace FluxoCaixa.Tests.Integration;

/// <summary>
/// Cada teste utiliza sua própria instância de <see cref="FluxoCaixaApiFactory"/> (e portanto seu
/// próprio arquivo SQLite), garantindo isolamento total entre testes.
/// </summary>
public class LancamentosEndpointsTests : IDisposable
{
    private static readonly DateOnly DataValida = new(2020, 1, 1);
    private static readonly DateOnly DataFutura = new(9999, 12, 31);

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly FluxoCaixaApiFactory _factory = new();
    private readonly HttpClient _client;

    public LancamentosEndpointsTests()
    {
        _client = _factory.CreateClient();
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task Post_com_lancamento_valido_deve_retornar_201_e_apontar_para_o_recurso_criado()
    {
        var request = new CriarLancamentoRequest(DataValida, 150.75m, TipoLancamento.Credito);

        var response = await _client.PostAsJsonAsync("/api/lancamentos", request, JsonOptions);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(response.Headers.Location);

        var body = await response.Content.ReadFromJsonAsync<LancamentoResponse>(JsonOptions);
        Assert.NotNull(body);
        Assert.True(body!.Id > 0);
        Assert.Equal(150.75m, body.Valor);
    }

    [Fact]
    public async Task Post_com_valor_zero_deve_retornar_400()
    {
        var request = new CriarLancamentoRequest(DataValida, 0m, TipoLancamento.Credito);

        var response = await _client.PostAsJsonAsync("/api/lancamentos", request, JsonOptions);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Post_com_valor_com_mais_de_duas_casas_decimais_deve_retornar_400()
    {
        var request = new CriarLancamentoRequest(DataValida, 10.999m, TipoLancamento.Credito);

        var response = await _client.PostAsJsonAsync("/api/lancamentos", request, JsonOptions);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Post_com_data_futura_deve_retornar_400()
    {
        var request = new CriarLancamentoRequest(DataFutura, 10m, TipoLancamento.Credito);

        var response = await _client.PostAsJsonAsync("/api/lancamentos", request, JsonOptions);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Post_com_tipo_numerico_zero_deve_retornar_400()
    {
        var response = await PostJsonBrutoAsync(
            $$"""{"data":"{{DataValida:yyyy-MM-dd}}","valor":10,"tipo":0}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Post_com_tipo_numerico_fora_do_enum_deve_retornar_400()
    {
        var response = await PostJsonBrutoAsync(
            $$"""{"data":"{{DataValida:yyyy-MM-dd}}","valor":10,"tipo":999}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Post_com_tipo_string_inexistente_deve_retornar_400()
    {
        var response = await PostJsonBrutoAsync(
            $$"""{"data":"{{DataValida:yyyy-MM-dd}}","valor":10,"tipo":"Inexistente"}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Get_por_id_existente_deve_retornar_200()
    {
        var criado = await CriarLancamentoAsync(DataValida, 25m, TipoLancamento.Debito);

        var response = await _client.GetAsync($"/api/lancamentos/{criado.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<LancamentoResponse>(JsonOptions);
        Assert.Equal(criado.Id, body!.Id);
    }

    [Fact]
    public async Task Get_por_id_inexistente_deve_retornar_404()
    {
        var response = await _client.GetAsync("/api/lancamentos/999999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Get_por_data_deve_retornar_lancamentos_esperados()
    {
        var data = new DateOnly(2021, 5, 10);
        await CriarLancamentoAsync(data, 10m, TipoLancamento.Credito);
        await CriarLancamentoAsync(data, 20m, TipoLancamento.Debito);
        await CriarLancamentoAsync(data.AddDays(-1), 30m, TipoLancamento.Credito);

        var response = await _client.GetAsync($"/api/lancamentos?data={data:yyyy-MM-dd}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<List<LancamentoResponse>>(JsonOptions);
        Assert.NotNull(body);
        Assert.Equal(2, body!.Count);
        Assert.All(body, l => Assert.Equal(data, l.Data));
    }

    [Fact]
    public async Task Get_sem_parametro_data_deve_retornar_400()
    {
        var response = await _client.GetAsync("/api/lancamentos");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Tipo_lancamento_deve_ser_representado_como_string_no_json()
    {
        var criado = await CriarLancamentoAsync(DataValida, 10m, TipoLancamento.Credito);

        var response = await _client.GetAsync($"/api/lancamentos/{criado.Id}");
        var textoJson = await response.Content.ReadAsStringAsync();

        Assert.Contains("\"tipo\":\"Credito\"", textoJson);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(10.5)]
    [InlineData(99.99)]
    public async Task Valor_persistido_deve_manter_precisao_monetaria(decimal valor)
    {
        var criado = await CriarLancamentoAsync(DataValida, valor, TipoLancamento.Credito);

        var response = await _client.GetAsync($"/api/lancamentos/{criado.Id}");
        var body = await response.Content.ReadFromJsonAsync<LancamentoResponse>(JsonOptions);

        Assert.Equal(valor, body!.Valor);
    }

    private async Task<LancamentoResponse> CriarLancamentoAsync(DateOnly data, decimal valor, TipoLancamento tipo)
    {
        var request = new CriarLancamentoRequest(data, valor, tipo);
        var response = await _client.PostAsJsonAsync("/api/lancamentos", request, JsonOptions);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<LancamentoResponse>(JsonOptions))!;
    }

    private Task<HttpResponseMessage> PostJsonBrutoAsync(string jsonBruto)
    {
        var conteudo = new StringContent(jsonBruto, Encoding.UTF8, "application/json");
        return _client.PostAsync("/api/lancamentos", conteudo);
    }
}
