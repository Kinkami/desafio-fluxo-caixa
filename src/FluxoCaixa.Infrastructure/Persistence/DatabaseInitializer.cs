using System.Reflection;

namespace FluxoCaixa.Infrastructure.Persistence;

/// <summary>
/// Executa o script SQL simples de criação do schema. Não utiliza framework de migrations.
/// </summary>
public sealed class DatabaseInitializer(SqliteConnectionFactory connectionFactory)
{
    private const string RecursoScript = "FluxoCaixa.Infrastructure.Persistence.Scripts.schema.sql";

    public async Task InicializarAsync(CancellationToken cancellationToken = default)
    {
        var script = await LerScriptAsync(cancellationToken);

        using var connection = await connectionFactory.CriarConexaoAbertaAsync(cancellationToken);
        var command = connection.CreateCommand();
        command.CommandText = script;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<string> LerScriptAsync(CancellationToken cancellationToken)
    {
        await using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(RecursoScript)
            ?? throw new InvalidOperationException($"Script de inicialização '{RecursoScript}' não encontrado.");

        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync(cancellationToken);
    }
}
