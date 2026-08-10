using FluxoCaixa.Application.Consolidacoes;
using FluxoCaixa.Application.Lancamentos;
using FluxoCaixa.Domain.Enums;
using FluxoCaixa.Domain.Exceptions;
using FluxoCaixa.Tests.Application.Fakes;
using Microsoft.Extensions.Logging.Abstractions;

namespace FluxoCaixa.Tests.Application;

public class ConsolidacaoServiceTests
{
    private static (ConsolidacaoService Consolidacao, LancamentoService Lancamento) CriarServicos(TimeProvider timeProvider)
    {
        var lancamentoRepositorio = new LancamentoRepositoryFalso();
        var consolidacaoRepositorio = new ConsolidacaoRepositoryFalso(lancamentoRepositorio);

        var lancamentoService = new LancamentoService(lancamentoRepositorio, timeProvider, NullLogger<LancamentoService>.Instance);
        var consolidacaoService = new ConsolidacaoService(
            lancamentoRepositorio,
            consolidacaoRepositorio,
            timeProvider,
            NullLogger<ConsolidacaoService>.Instance);

        return (consolidacaoService, lancamentoService);
    }

    private static (ConsolidacaoService Consolidacao, LancamentoService Lancamento, ConsolidacaoRepositoryFalso Repositorio) CriarServicosComRepositorio(
        TimeProvider timeProvider)
    {
        var lancamentoRepositorio = new LancamentoRepositoryFalso();
        var consolidacaoRepositorio = new ConsolidacaoRepositoryFalso(lancamentoRepositorio);

        var lancamentoService = new LancamentoService(lancamentoRepositorio, timeProvider, NullLogger<LancamentoService>.Instance);
        var consolidacaoService = new ConsolidacaoService(
            lancamentoRepositorio,
            consolidacaoRepositorio,
            timeProvider,
            NullLogger<ConsolidacaoService>.Instance);

        return (consolidacaoService, lancamentoService, consolidacaoRepositorio);
    }

    [Fact]
    public async Task Deve_listar_datas_pendentes_com_lancamentos_nao_consolidados()
    {
        var timeProvider = new TimeProviderFalso(new DateTimeOffset(2026, 8, 7, 10, 0, 0, TimeSpan.Zero));
        var (consolidacaoService, lancamentoService) = CriarServicos(timeProvider);
        var data = new DateOnly(2026, 8, 5);

        await lancamentoService.CriarAsync(new CriarLancamentoRequest(data, 10m, TipoLancamento.Credito), CancellationToken.None);

        var pendentes = await consolidacaoService.ListarDatasPendentesAsync(CancellationToken.None);

        Assert.Contains(data, pendentes);
    }

    [Fact]
    public async Task D0_nao_deve_aparecer_como_pendente()
    {
        var hoje = new DateOnly(2026, 8, 7);
        var timeProvider = new TimeProviderFalso(new DateTimeOffset(2026, 8, 7, 10, 0, 0, TimeSpan.Zero));
        var (consolidacaoService, lancamentoService) = CriarServicos(timeProvider);

        await lancamentoService.CriarAsync(new CriarLancamentoRequest(hoje, 10m, TipoLancamento.Credito), CancellationToken.None);

        var pendentes = await consolidacaoService.ListarDatasPendentesAsync(CancellationToken.None);

        Assert.DoesNotContain(hoje, pendentes);
    }

    [Fact]
    public async Task Data_futura_nao_deve_aparecer_como_pendente()
    {
        var timeProvider = new TimeProviderFalso(new DateTimeOffset(2026, 8, 7, 10, 0, 0, TimeSpan.Zero));
        var (consolidacaoService, _) = CriarServicos(timeProvider);

        var pendentes = await consolidacaoService.ListarDatasPendentesAsync(CancellationToken.None);

        Assert.DoesNotContain(new DateOnly(2026, 8, 8), pendentes);
    }

    [Fact]
    public async Task Deve_consolidar_data_valida_com_lancamentos()
    {
        var timeProvider = new TimeProviderFalso(new DateTimeOffset(2026, 8, 7, 10, 0, 0, TimeSpan.Zero));
        var (consolidacaoService, lancamentoService) = CriarServicos(timeProvider);
        var data = new DateOnly(2026, 8, 6);

        await lancamentoService.CriarAsync(new CriarLancamentoRequest(data, 1000m, TipoLancamento.Credito), CancellationToken.None);
        await lancamentoService.CriarAsync(new CriarLancamentoRequest(data, 200m, TipoLancamento.Debito), CancellationToken.None);

        var resultado = await consolidacaoService.ConsolidarAsync(data, CancellationToken.None);

        Assert.Equal(1000m, resultado.TotalCreditos);
        Assert.Equal(200m, resultado.TotalDebitos);
        Assert.Equal(800m, resultado.Saldo);
    }

    [Fact]
    public async Task Consolidar_data_sem_lancamentos_deve_lancar_erro_de_dominio()
    {
        var timeProvider = new TimeProviderFalso(new DateTimeOffset(2026, 8, 7, 10, 0, 0, TimeSpan.Zero));
        var (consolidacaoService, _) = CriarServicos(timeProvider);

        await Assert.ThrowsAsync<DomainException>(
            () => consolidacaoService.ConsolidarAsync(new DateOnly(2026, 8, 6), CancellationToken.None));
    }

    [Fact]
    public async Task Consolidar_D0_deve_ser_rejeitado()
    {
        var hoje = new DateOnly(2026, 8, 7);
        var timeProvider = new TimeProviderFalso(new DateTimeOffset(2026, 8, 7, 10, 0, 0, TimeSpan.Zero));
        var (consolidacaoService, lancamentoService) = CriarServicos(timeProvider);

        await lancamentoService.CriarAsync(new CriarLancamentoRequest(hoje, 10m, TipoLancamento.Credito), CancellationToken.None);

        await Assert.ThrowsAsync<DomainException>(() => consolidacaoService.ConsolidarAsync(hoje, CancellationToken.None));
    }

    [Fact]
    public async Task Consolidar_data_futura_deve_ser_rejeitada()
    {
        var timeProvider = new TimeProviderFalso(new DateTimeOffset(2026, 8, 7, 10, 0, 0, TimeSpan.Zero));
        var (consolidacaoService, _) = CriarServicos(timeProvider);

        await Assert.ThrowsAsync<DomainException>(
            () => consolidacaoService.ConsolidarAsync(new DateOnly(2026, 8, 8), CancellationToken.None));
    }

    [Fact]
    public async Task Hoje_utilizado_na_consolidacao_deve_vir_do_time_provider()
    {
        var timeProvider = new TimeProviderFalso(new DateTimeOffset(2026, 8, 7, 3, 0, 0, TimeSpan.Zero));
        var (consolidacaoService, lancamentoService) = CriarServicos(timeProvider);
        var ontem = new DateOnly(2026, 8, 6);

        await lancamentoService.CriarAsync(new CriarLancamentoRequest(ontem, 10m, TipoLancamento.Credito), CancellationToken.None);

        // Consolidável porque, segundo o TimeProviderFalso, hoje é 2026-08-07.
        var resultado = await consolidacaoService.ConsolidarAsync(ontem, CancellationToken.None);

        Assert.Equal(ontem, resultado.Data);
    }

    [Fact]
    public async Task ConsolidadoEm_deve_ser_produzido_a_partir_do_relogio_controlado()
    {
        var instante = new DateTimeOffset(2026, 8, 7, 15, 30, 0, TimeSpan.Zero);
        var timeProvider = new TimeProviderFalso(instante);
        var (consolidacaoService, lancamentoService) = CriarServicos(timeProvider);
        var ontem = new DateOnly(2026, 8, 6);

        await lancamentoService.CriarAsync(new CriarLancamentoRequest(ontem, 10m, TipoLancamento.Credito), CancellationToken.None);

        var resultado = await consolidacaoService.ConsolidarAsync(ontem, CancellationToken.None);

        Assert.Equal(instante, resultado.ConsolidadoEm);
    }

    [Fact]
    public async Task Deve_consultar_consolidacao_existente_por_data()
    {
        var timeProvider = new TimeProviderFalso(new DateTimeOffset(2026, 8, 7, 10, 0, 0, TimeSpan.Zero));
        var (consolidacaoService, lancamentoService) = CriarServicos(timeProvider);
        var data = new DateOnly(2026, 8, 6);
        await lancamentoService.CriarAsync(new CriarLancamentoRequest(data, 10m, TipoLancamento.Credito), CancellationToken.None);
        await consolidacaoService.ConsolidarAsync(data, CancellationToken.None);

        var consultado = await consolidacaoService.ObterPorDataAsync(data, CancellationToken.None);

        Assert.NotNull(consultado);
        Assert.Equal(data, consultado!.Data);
    }

    [Fact]
    public async Task Consultar_data_sem_consolidacao_deve_retornar_nulo()
    {
        var timeProvider = new TimeProviderFalso(new DateTimeOffset(2026, 8, 7, 10, 0, 0, TimeSpan.Zero));
        var (consolidacaoService, _) = CriarServicos(timeProvider);

        var consultado = await consolidacaoService.ObterPorDataAsync(new DateOnly(2026, 8, 6), CancellationToken.None);

        Assert.Null(consultado);
    }

    [Fact]
    public async Task Reconsolidacao_deve_utilizar_o_novo_watermark_apos_lancamento_retroativo()
    {
        var timeProvider = new TimeProviderFalso(new DateTimeOffset(2026, 8, 7, 10, 0, 0, TimeSpan.Zero));
        var (consolidacaoService, lancamentoService) = CriarServicos(timeProvider);
        var data = new DateOnly(2026, 8, 6);

        await lancamentoService.CriarAsync(new CriarLancamentoRequest(data, 100m, TipoLancamento.Credito), CancellationToken.None);
        var primeira = await consolidacaoService.ConsolidarAsync(data, CancellationToken.None);

        await lancamentoService.CriarAsync(new CriarLancamentoRequest(data, 50m, TipoLancamento.Credito), CancellationToken.None);
        var segunda = await consolidacaoService.ConsolidarAsync(data, CancellationToken.None);

        Assert.Equal(100m, primeira.TotalCreditos);
        Assert.Equal(150m, segunda.TotalCreditos);
    }

    [Fact]
    public async Task Falha_ao_persistir_nao_deve_apagar_consolidado_anterior()
    {
        var timeProvider = new TimeProviderFalso(new DateTimeOffset(2026, 8, 7, 10, 0, 0, TimeSpan.Zero));
        var (consolidacaoService, lancamentoService, repositorio) = CriarServicosComRepositorio(timeProvider);
        var data = new DateOnly(2026, 8, 6);

        await lancamentoService.CriarAsync(new CriarLancamentoRequest(data, 100m, TipoLancamento.Credito), CancellationToken.None);
        var consolidadoValido = await consolidacaoService.ConsolidarAsync(data, CancellationToken.None);

        await lancamentoService.CriarAsync(new CriarLancamentoRequest(data, 50m, TipoLancamento.Credito), CancellationToken.None);
        repositorio.DeveFalharAoSalvar = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() => consolidacaoService.ConsolidarAsync(data, CancellationToken.None));

        repositorio.DeveFalharAoSalvar = false;
        var aindaVigente = await consolidacaoService.ObterPorDataAsync(data, CancellationToken.None);

        Assert.NotNull(aindaVigente);
        Assert.Equal(consolidadoValido.TotalCreditos, aindaVigente!.TotalCreditos);
    }
}
