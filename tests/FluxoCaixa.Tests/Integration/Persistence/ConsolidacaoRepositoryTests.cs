using FluxoCaixa.Domain.Entities;
using FluxoCaixa.Domain.Enums;

namespace FluxoCaixa.Tests.Integration.Persistence;

/// <summary>
/// Prova, contra SQLite real, o upsert atômico protegido por watermark, a proteção contra
/// regressão sob concorrência real e a detecção de pendência por watermark de Id.
/// </summary>
public class ConsolidacaoRepositoryTests : IAsyncLifetime
{
    private static readonly DateOnly HojeReferencia = DateOnly.MaxValue;

    private PersistenceTestDatabase _db = null!;

    public async Task InitializeAsync() => _db = await PersistenceTestDatabase.CriarAsync();

    public Task DisposeAsync()
    {
        _db.Dispose();
        return Task.CompletedTask;
    }

    private static ConsolidacaoDiaria CriarConsolidacao(DateOnly data, decimal creditos, decimal debitos, long watermark) =>
        ConsolidacaoDiaria.Criar(data, creditos, debitos, watermark, HojeReferencia, DateTimeOffset.UtcNow);

    private static Lancamento CriarLancamento(DateOnly data, decimal valor, TipoLancamento tipo) =>
        Lancamento.Criar(data, valor, tipo, DateOnly.MaxValue, DateTimeOffset.UtcNow);

    [Fact]
    public async Task Consolidacao_deve_ser_persistida_e_recuperada_corretamente()
    {
        var data = new DateOnly(2026, 8, 5);

        await _db.Consolidacoes.SalvarSeMaisRecenteAsync(CriarConsolidacao(data, 1000m, 200m, 102), CancellationToken.None);
        var recuperada = await _db.Consolidacoes.ObterPorDataAsync(data, CancellationToken.None);

        Assert.NotNull(recuperada);
        Assert.Equal(1000m, recuperada!.TotalCreditos);
        Assert.Equal(200m, recuperada.TotalDebitos);
        Assert.Equal(800m, recuperada.Saldo);
        Assert.Equal(102, recuperada.UltimoLancamentoIdConsolidado);
    }

    [Fact]
    public async Task Data_deve_ser_chave_unica_sem_registros_duplicados()
    {
        var data = new DateOnly(2026, 8, 5);

        await _db.Consolidacoes.SalvarSeMaisRecenteAsync(CriarConsolidacao(data, 100m, 0m, 1), CancellationToken.None);
        await _db.Consolidacoes.SalvarSeMaisRecenteAsync(CriarConsolidacao(data, 200m, 0m, 2), CancellationToken.None);

        Assert.Equal(1, await ContarRegistrosAsync(data));
    }

    [Fact]
    public async Task Upsert_com_watermark_maior_deve_atualizar_o_consolidado()
    {
        var data = new DateOnly(2026, 8, 5);
        await _db.Consolidacoes.SalvarSeMaisRecenteAsync(CriarConsolidacao(data, 100m, 0m, 100), CancellationToken.None);

        var vigente = await _db.Consolidacoes.SalvarSeMaisRecenteAsync(CriarConsolidacao(data, 150m, 0m, 101), CancellationToken.None);

        Assert.Equal(150m, vigente.TotalCreditos);
        Assert.Equal(101, vigente.UltimoLancamentoIdConsolidado);
    }

    [Fact]
    public async Task Upsert_com_watermark_menor_nao_deve_sobrescrever_o_consolidado_atual()
    {
        var data = new DateOnly(2026, 8, 5);
        await _db.Consolidacoes.SalvarSeMaisRecenteAsync(CriarConsolidacao(data, 150m, 0m, 101), CancellationToken.None);

        var resultado = await _db.Consolidacoes.SalvarSeMaisRecenteAsync(CriarConsolidacao(data, 100m, 0m, 100), CancellationToken.None);

        Assert.Equal(150m, resultado.TotalCreditos);
        Assert.Equal(101, resultado.UltimoLancamentoIdConsolidado);

        var persistida = await _db.Consolidacoes.ObterPorDataAsync(data, CancellationToken.None);
        Assert.Equal(101, persistida!.UltimoLancamentoIdConsolidado);
    }

    [Fact]
    public async Task Upsert_com_watermark_igual_deve_manter_estado_consistente()
    {
        var data = new DateOnly(2026, 8, 5);
        await _db.Consolidacoes.SalvarSeMaisRecenteAsync(CriarConsolidacao(data, 100m, 0m, 100), CancellationToken.None);

        var resultado = await _db.Consolidacoes.SalvarSeMaisRecenteAsync(CriarConsolidacao(data, 100m, 0m, 100), CancellationToken.None);

        Assert.Equal(100, resultado.UltimoLancamentoIdConsolidado);
        Assert.Equal(1, await ContarRegistrosAsync(data));
    }

    /// <summary>
    /// TESTE CRÍTICO — consolidações fora de ordem: B (watermark 101) termina antes de A
    /// (watermark 100), mas A não pode regredir o estado já persistido por B.
    /// </summary>
    [Fact]
    public async Task Consolidacoes_fora_de_ordem_nao_devem_causar_regressao()
    {
        var data = new DateOnly(2026, 8, 5);
        var consolidacaoA = CriarConsolidacao(data, 1000m, 0m, 100);
        var consolidacaoB = CriarConsolidacao(data, 1500m, 0m, 101);

        await _db.Consolidacoes.SalvarSeMaisRecenteAsync(consolidacaoB, CancellationToken.None);
        var resultadoDeA = await _db.Consolidacoes.SalvarSeMaisRecenteAsync(consolidacaoA, CancellationToken.None);

        Assert.Equal(101, resultadoDeA.UltimoLancamentoIdConsolidado);
        Assert.Equal(1500m, resultadoDeA.TotalCreditos);

        var vigente = await _db.Consolidacoes.ObterPorDataAsync(data, CancellationToken.None);
        Assert.Equal(101, vigente!.UltimoLancamentoIdConsolidado);
        Assert.Equal(1500m, vigente.TotalCreditos);
    }

    /// <summary>
    /// Cenário concorrente real: duas conexões SQLite distintas persistindo simultaneamente
    /// watermarks diferentes para a mesma Data. O resultado final deve ser sempre o maior
    /// watermark, independentemente de qual operação venceu a corrida.
    /// </summary>
    [Fact]
    public async Task Consolidacoes_concorrentes_com_watermarks_diferentes_devem_resultar_no_maior_watermark()
    {
        var data = new DateOnly(2026, 8, 5);
        var consolidacaoMenor = CriarConsolidacao(data, 1000m, 0m, 100);
        var consolidacaoMaior = CriarConsolidacao(data, 1500m, 0m, 101);

        await Task.WhenAll(
            _db.Consolidacoes.SalvarSeMaisRecenteAsync(consolidacaoMenor, CancellationToken.None),
            _db.Consolidacoes.SalvarSeMaisRecenteAsync(consolidacaoMaior, CancellationToken.None));

        var vigente = await _db.Consolidacoes.ObterPorDataAsync(data, CancellationToken.None);

        Assert.Equal(101, vigente!.UltimoLancamentoIdConsolidado);
        Assert.Equal(1500m, vigente.TotalCreditos);
        Assert.Equal(1, await ContarRegistrosAsync(data));
    }

    [Fact]
    public async Task Pendencia_sem_consolidacao_deve_ser_identificada()
    {
        var data = new DateOnly(2026, 8, 5);
        var hoje = data.AddDays(1);
        await _db.Lancamentos.InserirAsync(CriarLancamento(data, 100m, TipoLancamento.Credito), CancellationToken.None);

        var pendentes = await _db.Consolidacoes.ListarDatasPendentesAsync(hoje, CancellationToken.None);

        Assert.Contains(data, pendentes);
    }

    [Fact]
    public async Task Data_deve_deixar_de_ser_pendente_apos_consolidacao_no_watermark_atual()
    {
        var data = new DateOnly(2026, 8, 5);
        var hoje = data.AddDays(1);
        var ultimoId = await _db.Lancamentos.InserirAsync(CriarLancamento(data, 100m, TipoLancamento.Credito), CancellationToken.None);

        await _db.Consolidacoes.SalvarSeMaisRecenteAsync(CriarConsolidacao(data, 100m, 0m, ultimoId), CancellationToken.None);

        var pendentes = await _db.Consolidacoes.ListarDatasPendentesAsync(hoje, CancellationToken.None);

        Assert.DoesNotContain(data, pendentes);
    }

    [Fact]
    public async Task Novo_lancamento_retroativo_com_id_maior_deve_fazer_data_voltar_a_ficar_pendente()
    {
        var data = new DateOnly(2026, 8, 5);
        var hoje = data.AddDays(1);
        var ultimoId = await _db.Lancamentos.InserirAsync(CriarLancamento(data, 100m, TipoLancamento.Credito), CancellationToken.None);
        await _db.Consolidacoes.SalvarSeMaisRecenteAsync(CriarConsolidacao(data, 100m, 0m, ultimoId), CancellationToken.None);

        await _db.Lancamentos.InserirAsync(CriarLancamento(data, 50m, TipoLancamento.Credito), CancellationToken.None);

        var pendentes = await _db.Consolidacoes.ListarDatasPendentesAsync(hoje, CancellationToken.None);

        Assert.Contains(data, pendentes);
    }

    [Fact]
    public async Task Consolidacao_de_uma_data_nao_deve_interferir_em_outra()
    {
        var data1 = new DateOnly(2026, 8, 5);
        var data2 = new DateOnly(2026, 8, 6);
        var id1 = await _db.Lancamentos.InserirAsync(CriarLancamento(data1, 1000m, TipoLancamento.Credito), CancellationToken.None);
        var id2 = await _db.Lancamentos.InserirAsync(CriarLancamento(data2, 100m, TipoLancamento.Credito), CancellationToken.None);

        await _db.Consolidacoes.SalvarSeMaisRecenteAsync(CriarConsolidacao(data1, 1000m, 0m, id1), CancellationToken.None);
        Assert.Null(await _db.Consolidacoes.ObterPorDataAsync(data2, CancellationToken.None));

        await _db.Consolidacoes.SalvarSeMaisRecenteAsync(CriarConsolidacao(data2, 100m, 0m, id2), CancellationToken.None);
        var consolidacao1 = await _db.Consolidacoes.ObterPorDataAsync(data1, CancellationToken.None);

        Assert.Equal(1000m, consolidacao1!.TotalCreditos);
    }

    /// <summary>
    /// TESTE CRÍTICO — snapshot + novo lançamento: um lançamento inserido depois que o snapshot
    /// de agregação já foi obtido, mas antes da consolidação ser persistida com esse snapshot,
    /// não pode "desaparecer" da detecção de pendência. É isto que comprova a substituição da
    /// antiga estratégia por timestamp pela estratégia por watermark de Id.
    /// </summary>
    [Fact]
    public async Task Lancamento_inserido_apos_snapshot_e_antes_da_persistencia_permanece_detectavel_como_pendente()
    {
        var data = new DateOnly(2026, 8, 5);
        var hoje = data.AddDays(1);
        await _db.Lancamentos.InserirAsync(CriarLancamento(data, 100m, TipoLancamento.Credito), CancellationToken.None);

        // 1) snapshot obtido (equivalente ao que ConsolidacaoService faria antes de persistir).
        var resumo = await _db.Lancamentos.ObterResumoDiarioAsync(data, CancellationToken.None);

        // 2) enquanto isso, um novo lançamento da mesma data é registrado.
        await _db.Lancamentos.InserirAsync(CriarLancamento(data, 50m, TipoLancamento.Credito), CancellationToken.None);

        // 3) a consolidação é persistida usando o resumo antigo (snapshot já obtido em 1).
        var consolidacao = ConsolidacaoDiaria.Criar(data, resumo.TotalCreditos, resumo.TotalDebitos, resumo.UltimoLancamentoId, hoje, DateTimeOffset.UtcNow);
        await _db.Consolidacoes.SalvarSeMaisRecenteAsync(consolidacao, CancellationToken.None);

        // 4) a data deve continuar pendente: existe lançamento com Id maior que o watermark persistido.
        var pendentes = await _db.Consolidacoes.ListarDatasPendentesAsync(hoje, CancellationToken.None);

        Assert.Contains(data, pendentes);
    }

    private async Task<int> ContarRegistrosAsync(DateOnly data)
    {
        using var connection = await _db.ConnectionFactory.CriarConexaoAbertaAsync(CancellationToken.None);
        var comando = connection.CreateCommand();
        comando.CommandText = "SELECT COUNT(*) FROM ConsolidacoesDiarias WHERE Data = $data";
        comando.Parameters.AddWithValue("$data", data.ToString("yyyy-MM-dd"));

        var resultado = await comando.ExecuteScalarAsync();
        return Convert.ToInt32(resultado);
    }
}
