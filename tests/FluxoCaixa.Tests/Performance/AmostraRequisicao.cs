using System.Net;

namespace FluxoCaixa.Tests.Performance;

/// <summary>
/// Resultado individual de uma requisição medida: duração e o desfecho (status HTTP ou o tipo da
/// exceção, quando a requisição falhou antes de produzir uma resposta).
/// </summary>
public sealed record AmostraRequisicao(TimeSpan Duracao, HttpStatusCode? StatusCode, string? TipoExcecao)
{
    public bool Sucesso => StatusCode == HttpStatusCode.OK;

    /// <summary>
    /// Chave legível do desfecho, usada para agrupar falhas no relatório (ex.: "HTTP 500",
    /// "SqliteException").
    /// </summary>
    public string Desfecho => StatusCode is not null ? $"HTTP {(int)StatusCode}" : TipoExcecao ?? "Desconhecido";
}
