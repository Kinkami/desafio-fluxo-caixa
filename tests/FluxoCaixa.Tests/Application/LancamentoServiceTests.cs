using FluxoCaixa.Application.Lancamentos;
using FluxoCaixa.Domain.Enums;
using FluxoCaixa.Domain.Exceptions;
using FluxoCaixa.Tests.Application.Fakes;
using Microsoft.Extensions.Logging.Abstractions;

namespace FluxoCaixa.Tests.Application;

public class LancamentoServiceTests
{
    private static LancamentoService CriarService(TimeProvider timeProvider, out LancamentoRepositoryFalso repositorio)
    {
        repositorio = new LancamentoRepositoryFalso();
        return new LancamentoService(repositorio, timeProvider, NullLogger<LancamentoService>.Instance);
    }

    [Fact]
    public async Task Deve_criar_lancamento_e_retornar_id_gerado()
    {
        var timeProvider = new TimeProviderFalso(new DateTimeOffset(2026, 8, 7, 10, 0, 0, TimeSpan.Zero));
        var service = CriarService(timeProvider, out _);

        var response = await service.CriarAsync(
            new CriarLancamentoRequest(new DateOnly(2026, 8, 7), 150.75m, TipoLancamento.Credito),
            CancellationToken.None);

        Assert.True(response.Id > 0);
        Assert.Equal(150.75m, response.Valor);
        Assert.Equal(TipoLancamento.Credito, response.Tipo);
    }

    [Fact]
    public async Task Deve_utilizar_data_local_do_time_provider_como_referencia_de_hoje()
    {
        var timeProvider = new TimeProviderFalso(new DateTimeOffset(2026, 8, 7, 3, 0, 0, TimeSpan.Zero));
        var service = CriarService(timeProvider, out _);

        var response = await service.CriarAsync(
            new CriarLancamentoRequest(new DateOnly(2026, 8, 7), 10m, TipoLancamento.Credito),
            CancellationToken.None);

        Assert.Equal(new DateOnly(2026, 8, 7), response.Data);
    }

    [Fact]
    public async Task Deve_rejeitar_lancamento_futuro_de_acordo_com_o_relogio_controlado()
    {
        var timeProvider = new TimeProviderFalso(new DateTimeOffset(2026, 8, 7, 3, 0, 0, TimeSpan.Zero));
        var service = CriarService(timeProvider, out _);

        await Assert.ThrowsAsync<DomainException>(() => service.CriarAsync(
            new CriarLancamentoRequest(new DateOnly(2026, 8, 8), 10m, TipoLancamento.Credito),
            CancellationToken.None));
    }

    [Fact]
    public async Task CriadoEm_deve_ser_produzido_a_partir_do_relogio_controlado()
    {
        var instante = new DateTimeOffset(2026, 8, 7, 15, 30, 0, TimeSpan.Zero);
        var timeProvider = new TimeProviderFalso(instante);
        var service = CriarService(timeProvider, out _);

        var response = await service.CriarAsync(
            new CriarLancamentoRequest(new DateOnly(2026, 8, 7), 10m, TipoLancamento.Credito),
            CancellationToken.None);

        Assert.Equal(instante, response.CriadoEm);
    }

    [Fact]
    public async Task Deve_obter_lancamento_por_id()
    {
        var timeProvider = new TimeProviderFalso(new DateTimeOffset(2026, 8, 7, 10, 0, 0, TimeSpan.Zero));
        var service = CriarService(timeProvider, out _);
        var criado = await service.CriarAsync(
            new CriarLancamentoRequest(new DateOnly(2026, 8, 7), 42m, TipoLancamento.Debito),
            CancellationToken.None);

        var obtido = await service.ObterPorIdAsync(criado.Id, CancellationToken.None);

        Assert.NotNull(obtido);
        Assert.Equal(criado.Id, obtido!.Id);
        Assert.Equal(42m, obtido.Valor);
    }

    [Fact]
    public async Task Deve_retornar_nulo_ao_obter_id_inexistente()
    {
        var timeProvider = new TimeProviderFalso(new DateTimeOffset(2026, 8, 7, 10, 0, 0, TimeSpan.Zero));
        var service = CriarService(timeProvider, out _);

        var obtido = await service.ObterPorIdAsync(999, CancellationToken.None);

        Assert.Null(obtido);
    }

    [Fact]
    public async Task Deve_listar_lancamentos_por_data()
    {
        var timeProvider = new TimeProviderFalso(new DateTimeOffset(2026, 8, 7, 10, 0, 0, TimeSpan.Zero));
        var service = CriarService(timeProvider, out _);
        var data = new DateOnly(2026, 8, 7);
        var outraData = new DateOnly(2026, 8, 6);

        await service.CriarAsync(new CriarLancamentoRequest(data, 10m, TipoLancamento.Credito), CancellationToken.None);
        await service.CriarAsync(new CriarLancamentoRequest(data, 20m, TipoLancamento.Debito), CancellationToken.None);
        await service.CriarAsync(new CriarLancamentoRequest(outraData, 30m, TipoLancamento.Credito), CancellationToken.None);

        var resultado = await service.ListarPorDataAsync(data, CancellationToken.None);

        Assert.Equal(2, resultado.Count);
        Assert.All(resultado, r => Assert.Equal(data, r.Data));
    }

    [Fact]
    public void LancamentoService_nao_deve_depender_de_conceitos_de_consolidacao()
    {
        var construtor = typeof(LancamentoService).GetConstructors().Single();
        var tiposDependencias = construtor.GetParameters().Select(p => p.ParameterType);

        var camposPrivados = typeof(LancamentoService)
            .GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .Select(f => f.FieldType);

        var tiposRelacionados = tiposDependencias.Concat(camposPrivados)
            .Where(t => t.Name.Contains("Consolidacao", StringComparison.OrdinalIgnoreCase));

        Assert.Empty(tiposRelacionados);
    }
}
