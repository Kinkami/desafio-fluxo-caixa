using Microsoft.Data.Sqlite;

namespace FluxoCaixa.Infrastructure.Persistence;

public sealed class SqliteConnectionFactory(string connectionString)
{
    public async Task<SqliteConnection> CriarConexaoAbertaAsync(CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }
}
