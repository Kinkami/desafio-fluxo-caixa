using System.Diagnostics;

namespace FluxoCaixa.Tests.Performance;

/// <summary>
/// Dispara requisições HTTP POST concorrentes, todas liberadas pelo mesmo gate assíncrono, e
/// mede cada uma individualmente. As Tasks são criadas (e já aguardando o gate) antes da
/// liberação, conforme o mecanismo simples descrito para o experimento de desempenho.
/// </summary>
internal static class DisparadorConcorrente
{
    public static async Task<(IReadOnlyList<AmostraRequisicao> Amostras, TimeSpan TempoTotal)> DispararPostsAsync(
        HttpClient client,
        IReadOnlyList<string> caminhos)
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var tarefas = caminhos
            .Select(caminho => Task.Run(() => ExecutarUmaAsync(client, caminho, gate.Task)))
            .ToList();

        var cronometroTotal = Stopwatch.StartNew();
        gate.SetResult();

        var amostras = await Task.WhenAll(tarefas);
        cronometroTotal.Stop();

        return (amostras, cronometroTotal.Elapsed);
    }

    private static async Task<AmostraRequisicao> ExecutarUmaAsync(HttpClient client, string caminho, Task gate)
    {
        await gate;

        var cronometro = Stopwatch.StartNew();
        try
        {
            using var response = await client.PostAsync(caminho, content: null);
            cronometro.Stop();
            return new AmostraRequisicao(cronometro.Elapsed, response.StatusCode, null);
        }
        catch (Exception ex)
        {
            cronometro.Stop();
            return new AmostraRequisicao(cronometro.Elapsed, null, ex.GetType().Name);
        }
    }
}
