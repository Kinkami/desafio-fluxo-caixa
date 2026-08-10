using FluxoCaixa.Domain.Entities;
using FluxoCaixa.Domain.Enums;

namespace FluxoCaixa.Tests.Integration.Persistence;

/// <summary>
/// Prova, contra SQLite real, que o resumo diário usado pela consolidação é obtido em uma única
/// operação de agregação consistente.
/// </summary>
public class LancamentoRepositoryAggregationTests : IAsyncLifetime
{
    private PersistenceTestDatabase _db = null!;

    public async Task InitializeAsync() => _db = await PersistenceTestDatabase.CriarAsync();

    public Task DisposeAsync()
    {
        _db.Dispose();
        return Task.CompletedTask;
    }

    private static Lancamento CriarLancamento(DateOnly data, decimal valor, TipoLancamento tipo) =>
        Lancamento.Criar(data, valor, tipo, DateOnly.MaxValue, DateTimeOffset.UtcNow);

    [Fact]
    public async Task Resumo_diario_deve_agregar_totais_e_watermark_em_uma_unica_operacao()
    {
        var data = new DateOnly(2026, 8, 5);
        await _db.Lancamentos.InserirAsync(CriarLancamento(data, 1000m, TipoLancamento.Credito), CancellationToken.None);
        var ultimoId = await _db.Lancamentos.InserirAsync(CriarLancamento(data, 200m, TipoLancamento.Debito), CancellationToken.None);

        var resumo = await _db.Lancamentos.ObterResumoDiarioAsync(data, CancellationToken.None);

        Assert.Equal(1000m, resumo.TotalCreditos);
        Assert.Equal(200m, resumo.TotalDebitos);
        Assert.Equal(ultimoId, resumo.UltimoLancamentoId);
        Assert.Equal(2, resumo.QuantidadeLancamentos);
        Assert.True(resumo.PossuiLancamentos);
    }

    [Fact]
    public async Task Resumo_diario_de_data_sem_lancamentos_deve_indicar_ausencia_de_lancamentos()
    {
        var resumo = await _db.Lancamentos.ObterResumoDiarioAsync(new DateOnly(2026, 8, 5), CancellationToken.None);

        Assert.False(resumo.PossuiLancamentos);
        Assert.Equal(0, resumo.QuantidadeLancamentos);
        Assert.Equal(0m, resumo.TotalCreditos);
        Assert.Equal(0m, resumo.TotalDebitos);
    }

    [Fact]
    public async Task Resumo_diario_deve_considerar_somente_a_data_solicitada()
    {
        var data = new DateOnly(2026, 8, 5);
        var outraData = data.AddDays(1);
        await _db.Lancamentos.InserirAsync(CriarLancamento(data, 100m, TipoLancamento.Credito), CancellationToken.None);
        await _db.Lancamentos.InserirAsync(CriarLancamento(outraData, 999m, TipoLancamento.Credito), CancellationToken.None);

        var resumo = await _db.Lancamentos.ObterResumoDiarioAsync(data, CancellationToken.None);

        Assert.Equal(100m, resumo.TotalCreditos);
        Assert.Equal(1, resumo.QuantidadeLancamentos);
    }
}
