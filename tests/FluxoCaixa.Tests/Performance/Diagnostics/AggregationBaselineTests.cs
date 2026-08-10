using System.Net;
using FluxoCaixa.Domain.Entities;
using FluxoCaixa.Domain.Enums;
using FluxoCaixa.Tests.Integration.Persistence;
using Xunit.Abstractions;

namespace FluxoCaixa.Tests.Performance.Diagnostics;

/// <summary>
/// DIAGNÓSTICO — NÃO valida o requisito não funcional de performance. Mede exclusivamente o
/// custo concorrente de <c>ILancamentoRepository.ObterResumoDiarioAsync</c> (a agregação
/// SUM/MAX(Id)/COUNT usada pela consolidação) contra SQLite real, sem nenhuma escrita durante a
/// janela medida, isolando esse componente do caso de uso completo de consolidação.
/// </summary>
[Trait("Category", "Performance")]
[Trait("Diagnostico", "true")]
public class AggregationBaselineTests
{
    private const int QuantidadeRequisicoes = 50;
    private const int QuantidadeExecucoes = 3;

    private static readonly DateOnly DataBase = new(2026, 8, 9);

    private readonly ITestOutputHelper _output;

    public AggregationBaselineTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public async Task Baseline_Aggregate_mesma_data_50_concorrentes()
    {
        for (var execucao = 1; execucao <= QuantidadeExecucoes; execucao++)
        {
            using var db = await PersistenceTestDatabase.CriarAsync();

            // Preparação fora da janela medida: alguns lançamentos na mesma data.
            for (var i = 0; i < 5; i++)
            {
                await db.Lancamentos.InserirAsync(CriarLancamento(DataBase, 100m + i, TipoLancamento.Credito), CancellationToken.None);
            }

            var operacoes = Enumerable.Range(0, QuantidadeRequisicoes)
                .Select(_ => (Func<Task<HttpStatusCode>>)(async () =>
                {
                    await db.Lancamentos.ObterResumoDiarioAsync(DataBase, CancellationToken.None);
                    return HttpStatusCode.OK;
                }))
                .ToList();

            var (amostras, tempoTotal) = await ExecutorDiagnostico.ExecutarAsync(operacoes);
            var resultado = ResultadoDesempenho.Calcular("Aggregate read (sem escrita) — mesma data", execucao, amostras, tempoTotal);

            ImpressaoDiagnostico.Imprimir(_output, resultado);

            Assert.Equal(QuantidadeRequisicoes, resultado.TotalRequisicoes);
        }
    }

    [Fact]
    public async Task Baseline_Aggregate_datas_diferentes_50_concorrentes()
    {
        for (var execucao = 1; execucao <= QuantidadeExecucoes; execucao++)
        {
            using var db = await PersistenceTestDatabase.CriarAsync();
            var datas = Enumerable.Range(1, QuantidadeRequisicoes).Select(offset => DataBase.AddDays(-offset)).ToList();

            foreach (var data in datas)
            {
                await db.Lancamentos.InserirAsync(CriarLancamento(data, 100m, TipoLancamento.Credito), CancellationToken.None);
            }

            var operacoes = datas
                .Select(data => (Func<Task<HttpStatusCode>>)(async () =>
                {
                    await db.Lancamentos.ObterResumoDiarioAsync(data, CancellationToken.None);
                    return HttpStatusCode.OK;
                }))
                .ToList();

            var (amostras, tempoTotal) = await ExecutorDiagnostico.ExecutarAsync(operacoes);
            var resultado = ResultadoDesempenho.Calcular("Aggregate read (sem escrita) — datas diferentes", execucao, amostras, tempoTotal);

            ImpressaoDiagnostico.Imprimir(_output, resultado);

            Assert.Equal(QuantidadeRequisicoes, resultado.TotalRequisicoes);
        }
    }

    private static Lancamento CriarLancamento(DateOnly data, decimal valor, TipoLancamento tipo) =>
        Lancamento.Criar(data, valor, tipo, DateOnly.MaxValue, DateTimeOffset.UtcNow);
}
