using FluxoCaixa.Application.Abstractions.Persistence;
using FluxoCaixa.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FluxoCaixa.Infrastructure;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// A connection string é resolvida de forma preguiçosa, na primeira resolução do serviço,
    /// e não no momento deste registro. Isso é necessário porque em testes de integração
    /// (WebApplicationFactory) a configuração é sobrescrita apenas no momento do Build do host,
    /// após este método já ter sido chamado.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(_ =>
        {
            var connectionString = configuration.GetConnectionString("FluxoCaixa")
                ?? "Data Source=fluxocaixa.db";
            return new SqliteConnectionFactory(connectionString);
        });
        services.AddSingleton<DatabaseInitializer>();
        services.AddScoped<ILancamentoRepository, LancamentoRepository>();
        services.AddScoped<IConsolidacaoRepository, ConsolidacaoRepository>();

        return services;
    }
}
