using FluxoCaixa.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace FluxoCaixa.Tests.Integration.Persistence;

/// <summary>
/// Banco SQLite real, isolado em arquivo próprio e descartável, com o schema já inicializado,
/// para testes de Infrastructure que precisam provar comportamento real de Dapper/SQLite
/// (sem passar pelo host HTTP).
/// </summary>
public sealed class PersistenceTestDatabase : IDisposable
{
    private readonly string _databasePath;

    public SqliteConnectionFactory ConnectionFactory { get; }
    public LancamentoRepository Lancamentos { get; }
    public ConsolidacaoRepository Consolidacoes { get; }

    private PersistenceTestDatabase(string databasePath)
    {
        _databasePath = databasePath;
        ConnectionFactory = new SqliteConnectionFactory($"Data Source={databasePath}");
        Lancamentos = new LancamentoRepository(ConnectionFactory);
        Consolidacoes = new ConsolidacaoRepository(ConnectionFactory);
    }

    public static async Task<PersistenceTestDatabase> CriarAsync()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"fluxocaixa-persistence-tests-{Guid.NewGuid():N}.db");
        var database = new PersistenceTestDatabase(databasePath);

        await new DatabaseInitializer(database.ConnectionFactory).InicializarAsync();

        return database;
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();

        if (File.Exists(_databasePath))
        {
            File.Delete(_databasePath);
        }
    }
}
