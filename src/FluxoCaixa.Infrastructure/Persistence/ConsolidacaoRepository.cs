using System.Globalization;
using Dapper;
using FluxoCaixa.Application.Abstractions.Persistence;
using FluxoCaixa.Domain.Entities;

namespace FluxoCaixa.Infrastructure.Persistence;

public sealed class ConsolidacaoRepository(SqliteConnectionFactory connectionFactory) : IConsolidacaoRepository
{
    private const string FormatoData = "yyyy-MM-dd";

    public async Task<ConsolidacaoDiaria?> ObterPorDataAsync(DateOnly data, CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT Data, TotalCreditosCentavos, TotalDebitosCentavos, SaldoCentavos, UltimoLancamentoIdConsolidado, ConsolidadoEm
            FROM ConsolidacoesDiarias
            WHERE Data = @Data;
            """;

        using var connection = await connectionFactory.CriarConexaoAbertaAsync(cancellationToken);
        var command = new CommandDefinition(sql, new { Data = FormatarData(data) }, cancellationToken: cancellationToken);
        var row = await connection.QuerySingleOrDefaultAsync<ConsolidacaoRow>(command);

        return row is null ? null : ParaEntidade(row);
    }

    /// <summary>
    /// Upsert atômico protegido por watermark: a atualização só é aplicada quando o novo
    /// UltimoLancamentoIdConsolidado é maior ou igual ao já persistido. A condição participa da
    /// própria instrução SQL (cláusula WHERE do DO UPDATE), evitando a janela de corrida de um
    /// SELECT seguido de UPDATE em statements separados. Em seguida, a consolidação vigente
    /// (a que resultou da operação, seja ela a nova ou a que já estava mais atualizada) é lida e
    /// devolvida — uma tentativa obsoleta nunca é tratada como erro.
    /// </summary>
    public async Task<ConsolidacaoDiaria> SalvarSeMaisRecenteAsync(ConsolidacaoDiaria consolidacao, CancellationToken cancellationToken)
    {
        const string upsertSql = """
            INSERT INTO ConsolidacoesDiarias
                (Data, TotalCreditosCentavos, TotalDebitosCentavos, SaldoCentavos, UltimoLancamentoIdConsolidado, ConsolidadoEm)
            VALUES
                (@Data, @TotalCreditosCentavos, @TotalDebitosCentavos, @SaldoCentavos, @UltimoLancamentoIdConsolidado, @ConsolidadoEm)
            ON CONFLICT(Data) DO UPDATE SET
                TotalCreditosCentavos = excluded.TotalCreditosCentavos,
                TotalDebitosCentavos = excluded.TotalDebitosCentavos,
                SaldoCentavos = excluded.SaldoCentavos,
                UltimoLancamentoIdConsolidado = excluded.UltimoLancamentoIdConsolidado,
                ConsolidadoEm = excluded.ConsolidadoEm
            WHERE excluded.UltimoLancamentoIdConsolidado >= ConsolidacoesDiarias.UltimoLancamentoIdConsolidado;
            """;

        const string selecionarSql = """
            SELECT Data, TotalCreditosCentavos, TotalDebitosCentavos, SaldoCentavos, UltimoLancamentoIdConsolidado, ConsolidadoEm
            FROM ConsolidacoesDiarias
            WHERE Data = @Data;
            """;

        var dataFormatada = FormatarData(consolidacao.Data);

        using var connection = await connectionFactory.CriarConexaoAbertaAsync(cancellationToken);
        using var transaction = connection.BeginTransaction();

        var upsertCommand = new CommandDefinition(
            upsertSql,
            new
            {
                Data = dataFormatada,
                TotalCreditosCentavos = ParaCentavos(consolidacao.TotalCreditos),
                TotalDebitosCentavos = ParaCentavos(consolidacao.TotalDebitos),
                SaldoCentavos = ParaCentavos(consolidacao.Saldo),
                consolidacao.UltimoLancamentoIdConsolidado,
                ConsolidadoEm = FormatarInstante(consolidacao.ConsolidadoEm)
            },
            transaction,
            cancellationToken: cancellationToken);

        await connection.ExecuteAsync(upsertCommand);

        var selecionarCommand = new CommandDefinition(selecionarSql, new { Data = dataFormatada }, transaction, cancellationToken: cancellationToken);
        var vigente = await connection.QuerySingleAsync<ConsolidacaoRow>(selecionarCommand);

        transaction.Commit();

        return ParaEntidade(vigente);
    }

    public async Task<IReadOnlyList<DateOnly>> ListarDatasPendentesAsync(DateOnly hoje, CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT l.Data
            FROM (
                SELECT Data, MAX(Id) AS MaxId
                FROM Lancamentos
                WHERE Data < @Hoje
                GROUP BY Data
            ) l
            LEFT JOIN ConsolidacoesDiarias c ON c.Data = l.Data
            WHERE c.Data IS NULL OR l.MaxId > c.UltimoLancamentoIdConsolidado
            ORDER BY l.Data ASC;
            """;

        using var connection = await connectionFactory.CriarConexaoAbertaAsync(cancellationToken);
        var command = new CommandDefinition(sql, new { Hoje = FormatarData(hoje) }, cancellationToken: cancellationToken);
        var datas = await connection.QueryAsync<string>(command);

        return datas.Select(d => DateOnly.ParseExact(d, FormatoData, CultureInfo.InvariantCulture)).ToList();
    }

    private static ConsolidacaoDiaria ParaEntidade(ConsolidacaoRow row) => ConsolidacaoDiaria.Reconstruir(
        DateOnly.ParseExact(row.Data, FormatoData, CultureInfo.InvariantCulture),
        ParaDecimal(row.TotalCreditosCentavos),
        ParaDecimal(row.TotalDebitosCentavos),
        ParaDecimal(row.SaldoCentavos),
        row.UltimoLancamentoIdConsolidado,
        DateTimeOffset.Parse(row.ConsolidadoEm, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind));

    private static string FormatarData(DateOnly data) => data.ToString(FormatoData, CultureInfo.InvariantCulture);

    private static string FormatarInstante(DateTimeOffset instante) => instante.ToString("O", CultureInfo.InvariantCulture);

    /// <summary>
    /// Converte para centavos assumindo que o Domain já garantiu no máximo duas casas decimais,
    /// portanto a multiplicação por 100 produz sempre um valor inteiro exato. Saldo pode ser
    /// negativo (débitos maiores que créditos), o que a conversão suporta normalmente.
    /// </summary>
    private static long ParaCentavos(decimal valor)
    {
        checked
        {
            return (long)(valor * 100m);
        }
    }

    private static decimal ParaDecimal(long valorEmCentavos) => valorEmCentavos / 100m;

    private sealed record ConsolidacaoRow(
        string Data,
        long TotalCreditosCentavos,
        long TotalDebitosCentavos,
        long SaldoCentavos,
        long UltimoLancamentoIdConsolidado,
        string ConsolidadoEm);
}
