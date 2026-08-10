using FluxoCaixa.Application.Abstractions.Persistence;
using FluxoCaixa.Application.Consolidacoes;
using FluxoCaixa.Infrastructure;
using FluxoCaixa.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace FluxoCaixa.Tests.Performance.Diagnostics;

/// <summary>
/// Resolve, via o mesmo container de DI e a mesma extensão <c>AddInfrastructure</c> usados pela
/// API real (Program.cs), os componentes reais necessários para chamar
/// <see cref="ConsolidacaoService"/> diretamente — sem HTTP, Controller, serialização JSON ou
/// TestServer no caminho medido. Cada operação medida deve criar seu próprio escopo
/// (<see cref="IServiceProvider.CreateScope"/>) a partir de <see cref="Provider"/>, replicando o
/// escopo por requisição que o ASP.NET Core cria de verdade a cada chamada HTTP. Uso exclusivo em
/// diagnóstico.
/// </summary>
internal sealed class ConsolidacaoServiceDiretoFixture : IDisposable
{
    private readonly string _databasePath;
    private readonly ServiceProvider _provider;

    public IServiceProvider Provider => _provider;

    public ILancamentoRepository Lancamentos { get; }

    private ConsolidacaoServiceDiretoFixture(string databasePath, ServiceProvider provider, ILancamentoRepository lancamentos)
    {
        _databasePath = databasePath;
        _provider = provider;
        Lancamentos = lancamentos;
    }

    public static async Task<ConsolidacaoServiceDiretoFixture> CriarAsync(TimeProvider timeProvider)
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"fluxocaixa-service-direto-{Guid.NewGuid():N}.db");

        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:FluxoCaixa"] = $"Data Source={databasePath}"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<ILogger<ConsolidacaoService>>(NullLogger<ConsolidacaoService>.Instance);
        services.AddSingleton(timeProvider);
        services.AddScoped<ConsolidacaoService>();
        services.AddInfrastructure(configuration);

        var provider = services.BuildServiceProvider();

        using (var scope = provider.CreateScope())
        {
            var initializer = scope.ServiceProvider.GetRequiredService<DatabaseInitializer>();
            await initializer.InicializarAsync();
        }

        // Usado somente para seed fora da janela medida; não participa da medição.
        var lancamentos = provider.GetRequiredService<ILancamentoRepository>();

        return new ConsolidacaoServiceDiretoFixture(databasePath, provider, lancamentos);
    }

    public void Dispose()
    {
        _provider.Dispose();

        SqliteConnection.ClearAllPools();

        if (File.Exists(_databasePath))
        {
            File.Delete(_databasePath);
        }
    }
}
