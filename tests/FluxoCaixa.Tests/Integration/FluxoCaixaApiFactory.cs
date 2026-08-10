using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FluxoCaixa.Tests.Integration;

/// <summary>
/// Sobe a aplicação real (HTTP → Controller → Application → Domain → Repository → Dapper → SQLite)
/// contra um arquivo SQLite isolado e descartável, exclusivo desta instância de fábrica.
/// </summary>
public sealed class FluxoCaixaApiFactory : WebApplicationFactory<Program>
{
    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"fluxocaixa-tests-{Guid.NewGuid():N}.db");

    /// <summary>
    /// Definível antes do primeiro CreateClient(); permite testes que dependem de D0/data futura
    /// controlarem "hoje" sem depender do relógio real do sistema.
    /// </summary>
    public TimeProvider TimeProvider { get; set; } = TimeProvider.System;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, configBuilder) =>
        {
            configBuilder.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:FluxoCaixa"] = $"Data Source={_databasePath}"
            });
        });

        builder.ConfigureServices(services => services.AddSingleton(TimeProvider));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        // Microsoft.Data.Sqlite mantém conexões em um pool nativo; é preciso limpar o pool
        // para liberar o handle do arquivo antes de excluí-lo (necessário no Windows).
        SqliteConnection.ClearAllPools();

        if (File.Exists(_databasePath))
        {
            File.Delete(_databasePath);
        }
    }
}
