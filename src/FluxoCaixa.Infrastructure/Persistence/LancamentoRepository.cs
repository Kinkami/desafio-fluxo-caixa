using System.Globalization;
using Dapper;
using FluxoCaixa.Application.Abstractions.Persistence;
using FluxoCaixa.Domain.Entities;
using FluxoCaixa.Domain.Enums;

namespace FluxoCaixa.Infrastructure.Persistence;

public sealed class LancamentoRepository(SqliteConnectionFactory connectionFactory) : ILancamentoRepository
{
    private const string FormatoData = "yyyy-MM-dd";

    public async Task<long> InserirAsync(Lancamento lancamento, CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO Lancamentos (Data, ValorCentavos, Tipo, CriadoEm)
            VALUES (@Data, @ValorCentavos, @Tipo, @CriadoEm);
            SELECT last_insert_rowid();
            """;

        using var connection = await connectionFactory.CriarConexaoAbertaAsync(cancellationToken);
        var command = new CommandDefinition(
            sql,
            new
            {
                Data = FormatarData(lancamento.Data),
                ValorCentavos = ParaCentavos(lancamento.Valor),
                Tipo = lancamento.Tipo.ToString(),
                CriadoEm = FormatarCriadoEm(lancamento.CriadoEm)
            },
            cancellationToken: cancellationToken);

        return await connection.ExecuteScalarAsync<long>(command);
    }

    public async Task<Lancamento?> ObterPorIdAsync(long id, CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT Id, Data, ValorCentavos, Tipo, CriadoEm
            FROM Lancamentos
            WHERE Id = @Id;
            """;

        using var connection = await connectionFactory.CriarConexaoAbertaAsync(cancellationToken);
        var command = new CommandDefinition(sql, new { Id = id }, cancellationToken: cancellationToken);
        var row = await connection.QuerySingleOrDefaultAsync<LancamentoRow>(command);

        return row is null ? null : ParaEntidade(row);
    }

    public async Task<IReadOnlyList<Lancamento>> ListarPorDataAsync(DateOnly data, CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT Id, Data, ValorCentavos, Tipo, CriadoEm
            FROM Lancamentos
            WHERE Data = @Data
            ORDER BY CriadoEm, Id;
            """;

        using var connection = await connectionFactory.CriarConexaoAbertaAsync(cancellationToken);
        var command = new CommandDefinition(sql, new { Data = FormatarData(data) }, cancellationToken: cancellationToken);
        var rows = await connection.QueryAsync<LancamentoRow>(command);

        return rows.Select(ParaEntidade).ToList();
    }

    public async Task<ResumoDiarioLancamentos> ObterResumoDiarioAsync(DateOnly data, CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                COALESCE(SUM(CASE WHEN Tipo = 'Credito' THEN ValorCentavos ELSE 0 END), 0) AS TotalCreditosCentavos,
                COALESCE(SUM(CASE WHEN Tipo = 'Debito' THEN ValorCentavos ELSE 0 END), 0) AS TotalDebitosCentavos,
                COALESCE(MAX(Id), 0) AS UltimoLancamentoId,
                COUNT(*) AS QuantidadeLancamentos
            FROM Lancamentos
            WHERE Data = @Data;
            """;

        using var connection = await connectionFactory.CriarConexaoAbertaAsync(cancellationToken);
        var command = new CommandDefinition(sql, new { Data = FormatarData(data) }, cancellationToken: cancellationToken);
        var row = await connection.QuerySingleAsync<ResumoDiarioRow>(command);

        return new ResumoDiarioLancamentos(
            ParaDecimal(row.TotalCreditosCentavos),
            ParaDecimal(row.TotalDebitosCentavos),
            row.UltimoLancamentoId,
            checked((int)row.QuantidadeLancamentos));
    }

    private static Lancamento ParaEntidade(LancamentoRow row) => Lancamento.Reconstruir(
        row.Id,
        DateOnly.ParseExact(row.Data, FormatoData, CultureInfo.InvariantCulture),
        ParaDecimal(row.ValorCentavos),
        Enum.Parse<TipoLancamento>(row.Tipo),
        DateTimeOffset.Parse(row.CriadoEm, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind));

    private static string FormatarData(DateOnly data) => data.ToString(FormatoData, CultureInfo.InvariantCulture);

    private static string FormatarCriadoEm(DateTimeOffset criadoEm) => criadoEm.ToString("O", CultureInfo.InvariantCulture);

    /// <summary>
    /// Converte para centavos assumindo que o Domain já garantiu no máximo duas casas decimais,
    /// portanto a multiplicação por 100 produz sempre um valor inteiro exato.
    /// </summary>
    private static long ParaCentavos(decimal valor)
    {
        checked
        {
            return (long)(valor * 100m);
        }
    }

    private static decimal ParaDecimal(long valorEmCentavos) => valorEmCentavos / 100m;

    private sealed record LancamentoRow(long Id, string Data, long ValorCentavos, string Tipo, string CriadoEm);

    private sealed record ResumoDiarioRow(long TotalCreditosCentavos, long TotalDebitosCentavos, long UltimoLancamentoId, long QuantidadeLancamentos);
}
