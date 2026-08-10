using System.Net;
using FluxoCaixa.Application.Consolidacoes;
using FluxoCaixa.Domain.Entities;
using FluxoCaixa.Domain.Enums;
using FluxoCaixa.Tests.Application.Fakes;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace FluxoCaixa.Tests.Performance.Diagnostics;

/// <summary>
/// DIAGNÓSTICO — NÃO valida o requisito não funcional de performance e NÃO substitui o teste HTTP
/// oficial. Executa o caso de uso completo (<see cref="ConsolidacaoService.ConsolidarAsync"/>:
/// ObterResumoDiarioAsync → Domain → SalvarSeMaisRecenteAsync) com Application, Domain,
/// repositórios, Dapper e SQLite reais, resolvidos pelo mesmo container de DI da API real, mas
/// sem HTTP, Controller, JSON ou TestServer no caminho medido. Serve para isolar quanto do custo
/// observado no POST end-to-end pertence ao caso de uso em si versus à camada HTTP.
/// </summary>
[Trait("Category", "Performance")]
[Trait("Diagnostico", "true")]
public class ConsolidacaoServiceDirectTests
{
    private const int QuantidadeRequisicoes = 50;
    private const int QuantidadeExecucoes = 3;

    private static readonly DateTimeOffset InstanteAtual = new(2026, 8, 10, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Hoje = new(2026, 8, 10);

    private readonly ITestOutputHelper _output;

    public ConsolidacaoServiceDirectTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public async Task Direto_ConsolidacaoService_mesma_data_50_concorrentes()
    {
        for (var execucao = 1; execucao <= QuantidadeExecucoes; execucao++)
        {
            using var fixture = await ConsolidacaoServiceDiretoFixture.CriarAsync(new TimeProviderFalso(InstanteAtual));
            var data = Hoje.AddDays(-1);

            await fixture.Lancamentos.InserirAsync(CriarLancamento(data, 1000m, TipoLancamento.Credito), CancellationToken.None);
            await fixture.Lancamentos.InserirAsync(CriarLancamento(data, 200m, TipoLancamento.Debito), CancellationToken.None);

            var operacoes = Enumerable.Range(0, QuantidadeRequisicoes)
                .Select(_ => (Func<Task<HttpStatusCode>>)(async () =>
                {
                    // Escopo próprio por operação, replicando o escopo por requisição do ASP.NET Core.
                    using var escopo = fixture.Provider.CreateScope();
                    var servico = escopo.ServiceProvider.GetRequiredService<ConsolidacaoService>();
                    await servico.ConsolidarAsync(data, CancellationToken.None);
                    return HttpStatusCode.OK;
                }))
                .ToList();

            var (amostras, tempoTotal) = await ExecutorDiagnostico.ExecutarAsync(operacoes);
            var resultado = ResultadoDesempenho.Calcular("ConsolidacaoService direto (sem HTTP) — mesma data", execucao, amostras, tempoTotal);

            ImpressaoDiagnostico.Imprimir(_output, resultado);

            Assert.Equal(QuantidadeRequisicoes, resultado.TotalRequisicoes);
        }
    }

    [Fact]
    public async Task Direto_ConsolidacaoService_datas_diferentes_50_concorrentes()
    {
        for (var execucao = 1; execucao <= QuantidadeExecucoes; execucao++)
        {
            using var fixture = await ConsolidacaoServiceDiretoFixture.CriarAsync(new TimeProviderFalso(InstanteAtual));
            var datas = Enumerable.Range(2, QuantidadeRequisicoes).Select(offset => Hoje.AddDays(-offset)).ToList();

            foreach (var data in datas)
            {
                await fixture.Lancamentos.InserirAsync(CriarLancamento(data, 100m, TipoLancamento.Credito), CancellationToken.None);
            }

            var operacoes = datas
                .Select(data => (Func<Task<HttpStatusCode>>)(async () =>
                {
                    using var escopo = fixture.Provider.CreateScope();
                    var servico = escopo.ServiceProvider.GetRequiredService<ConsolidacaoService>();
                    await servico.ConsolidarAsync(data, CancellationToken.None);
                    return HttpStatusCode.OK;
                }))
                .ToList();

            var (amostras, tempoTotal) = await ExecutorDiagnostico.ExecutarAsync(operacoes);
            var resultado = ResultadoDesempenho.Calcular("ConsolidacaoService direto (sem HTTP) — datas diferentes", execucao, amostras, tempoTotal);

            ImpressaoDiagnostico.Imprimir(_output, resultado);

            Assert.Equal(QuantidadeRequisicoes, resultado.TotalRequisicoes);
        }
    }

    private static Lancamento CriarLancamento(DateOnly data, decimal valor, TipoLancamento tipo) =>
        Lancamento.Criar(data, valor, tipo, DateOnly.MaxValue, DateTimeOffset.UtcNow);
}
