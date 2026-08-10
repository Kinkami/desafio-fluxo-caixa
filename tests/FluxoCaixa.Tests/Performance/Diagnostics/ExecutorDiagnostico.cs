using System.Diagnostics;
using System.Net;

namespace FluxoCaixa.Tests.Performance.Diagnostics;

/// <summary>
/// Mesmo gate assíncrono e mesmo modelo de amostragem/métricas usados pelos testes que validam
/// o requisito (<see cref="AmostraRequisicao"/>, <see cref="ResultadoDesempenho"/>), generalizado
/// para qualquer operação assíncrona — não apenas POST HTTP — permitindo medir GET e chamadas
/// diretas ao Repository sob a mesma disciplina de concorrência.
///
/// Para operações sem status HTTP real (ex.: chamada direta ao Repository), o chamador deve
/// devolver <see cref="HttpStatusCode.OK"/> para indicar sucesso; qualquer exceção lançada é
/// capturada e registrada como falha, exatamente como nos demais testes de performance.
/// </summary>
internal static class ExecutorDiagnostico
{
    public static async Task<(IReadOnlyList<AmostraRequisicao> Amostras, TimeSpan TempoTotal)> ExecutarAsync(
        IReadOnlyList<Func<Task<HttpStatusCode>>> operacoes)
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var tarefas = operacoes
            .Select(operacao => Task.Run(() => ExecutarUmaAsync(operacao, gate.Task)))
            .ToList();

        var cronometroTotal = Stopwatch.StartNew();
        gate.SetResult();

        var amostras = await Task.WhenAll(tarefas);
        cronometroTotal.Stop();

        return (amostras, cronometroTotal.Elapsed);
    }

    private static async Task<AmostraRequisicao> ExecutarUmaAsync(Func<Task<HttpStatusCode>> operacao, Task gate)
    {
        await gate;

        var cronometro = Stopwatch.StartNew();
        try
        {
            var status = await operacao();
            cronometro.Stop();
            return new AmostraRequisicao(cronometro.Elapsed, status, null);
        }
        catch (Exception ex)
        {
            cronometro.Stop();
            return new AmostraRequisicao(cronometro.Elapsed, null, ex.GetType().Name);
        }
    }
}
