using System.Net;
using FluxoCaixa.Domain.Entities;
using FluxoCaixa.Tests.Integration.Persistence;
using Xunit.Abstractions;

namespace FluxoCaixa.Tests.Performance.Diagnostics;

/// <summary>
/// DIAGNÓSTICO — NÃO valida o requisito não funcional de performance e NÃO comprova o
/// comportamento do caminho HTTP end-to-end. Mede exclusivamente a capacidade de escrita
/// concorrente de <c>ConsolidacaoRepository.SalvarSeMaisRecenteAsync</c> contra SQLite real,
/// isolada de Controller/Application/serialização do pipeline HTTP, para ajudar a localizar se a
/// degradação observada no baseline end-to-end está concentrada no SQLite/Repository ou em outra
/// camada. Não passa pelo host ASP.NET Core.
/// </summary>
[Trait("Category", "Performance")]
[Trait("Diagnostico", "true")]
public class RepositoryWriteBaselineTests
{
    private const int QuantidadeRequisicoes = 50;

    // Referência de "hoje" apenas para satisfazer a invariante Data < Hoje do Domain; não
    // representa nenhum TimeProvider real (o Repository não conhece TimeProvider).
    private static readonly DateOnly HojeReferencia = DateOnly.MaxValue;
    private static readonly DateOnly DataBase = new(2026, 8, 9);

    private readonly ITestOutputHelper _output;

    public RepositoryWriteBaselineTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public async Task Baseline_Repository_write_mesma_data_50_concorrentes()
    {
        using var db = await PersistenceTestDatabase.CriarAsync();

        var operacoes = Enumerable.Range(1, QuantidadeRequisicoes)
            .Select(watermark => (Func<Task<HttpStatusCode>>)(async () =>
            {
                var consolidacao = ConsolidacaoDiaria.Criar(DataBase, 100m + watermark, 0m, watermark, HojeReferencia, DateTimeOffset.UtcNow);
                await db.Consolidacoes.SalvarSeMaisRecenteAsync(consolidacao, CancellationToken.None);
                return HttpStatusCode.OK;
            }))
            .ToList();

        var (amostras, tempoTotal) = await ExecutorDiagnostico.ExecutarAsync(operacoes);
        var resultado = ResultadoDesempenho.Calcular("Repository write (sem HTTP) — mesma data", 1, amostras, tempoTotal);

        ImpressaoDiagnostico.Imprimir(_output, resultado);

        // Sanidade: watermark protegido — o vigente deve ser o maior enviado (50), único registro.
        var vigente = await db.Consolidacoes.ObterPorDataAsync(DataBase, CancellationToken.None);
        Assert.NotNull(vigente);
        Assert.Equal(QuantidadeRequisicoes, vigente!.UltimoLancamentoIdConsolidado);
    }

    [Fact]
    public async Task Baseline_Repository_write_datas_diferentes_50_concorrentes()
    {
        using var db = await PersistenceTestDatabase.CriarAsync();
        var datas = Enumerable.Range(1, QuantidadeRequisicoes).Select(offset => DataBase.AddDays(-offset)).ToList();

        var operacoes = datas
            .Select(data => (Func<Task<HttpStatusCode>>)(async () =>
            {
                var consolidacao = ConsolidacaoDiaria.Criar(data, 100m, 0m, 1, HojeReferencia, DateTimeOffset.UtcNow);
                await db.Consolidacoes.SalvarSeMaisRecenteAsync(consolidacao, CancellationToken.None);
                return HttpStatusCode.OK;
            }))
            .ToList();

        var (amostras, tempoTotal) = await ExecutorDiagnostico.ExecutarAsync(operacoes);
        var resultado = ResultadoDesempenho.Calcular("Repository write (sem HTTP) — datas diferentes", 1, amostras, tempoTotal);

        ImpressaoDiagnostico.Imprimir(_output, resultado);

        foreach (var data in datas)
        {
            Assert.NotNull(await db.Consolidacoes.ObterPorDataAsync(data, CancellationToken.None));
        }
    }
}
