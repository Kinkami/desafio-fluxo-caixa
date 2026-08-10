using FluxoCaixa.Domain.Entities;
using FluxoCaixa.Domain.Exceptions;

namespace FluxoCaixa.Tests.Domain;

public class ConsolidacaoDiariaTests
{
    private static readonly DateOnly Hoje = new(2026, 8, 7);
    private static readonly DateOnly Ontem = Hoje.AddDays(-1);
    private static readonly DateTimeOffset ConsolidadoEm = new(2026, 8, 7, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Deve_criar_consolidacao_valida()
    {
        var consolidacao = ConsolidacaoDiaria.Criar(Ontem, 1000m, 200m, 102, Hoje, ConsolidadoEm);

        Assert.Equal(Ontem, consolidacao.Data);
        Assert.Equal(1000m, consolidacao.TotalCreditos);
        Assert.Equal(200m, consolidacao.TotalDebitos);
        Assert.Equal(102, consolidacao.UltimoLancamentoIdConsolidado);
        Assert.Equal(ConsolidadoEm, consolidacao.ConsolidadoEm);
    }

    [Fact]
    public void Deve_calcular_saldo_positivo_quando_creditos_maiores_que_debitos()
    {
        var consolidacao = ConsolidacaoDiaria.Criar(Ontem, 1000m, 200m, 1, Hoje, ConsolidadoEm);

        Assert.Equal(800m, consolidacao.Saldo);
    }

    [Fact]
    public void Deve_calcular_saldo_negativo_quando_debitos_maiores_que_creditos()
    {
        var consolidacao = ConsolidacaoDiaria.Criar(Ontem, 100m, 350m, 1, Hoje, ConsolidadoEm);

        Assert.Equal(-250m, consolidacao.Saldo);
    }

    [Fact]
    public void Deve_calcular_saldo_zero_quando_creditos_igual_debitos()
    {
        var consolidacao = ConsolidacaoDiaria.Criar(Ontem, 500m, 500m, 1, Hoje, ConsolidadoEm);

        Assert.Equal(0m, consolidacao.Saldo);
    }

    [Fact]
    public void Saldo_deve_ser_totalCreditos_menos_totalDebitos()
    {
        var consolidacao = ConsolidacaoDiaria.Criar(Ontem, 1500m, 750m, 1, Hoje, ConsolidadoEm);

        Assert.Equal(consolidacao.TotalCreditos - consolidacao.TotalDebitos, consolidacao.Saldo);
    }

    [Fact]
    public void Deve_rejeitar_total_de_creditos_negativo()
    {
        var excecao = Assert.Throws<DomainException>(
            () => ConsolidacaoDiaria.Criar(Ontem, -1m, 100m, 1, Hoje, ConsolidadoEm));

        Assert.Contains("créditos", excecao.Message);
    }

    [Fact]
    public void Deve_rejeitar_total_de_debitos_negativo()
    {
        var excecao = Assert.Throws<DomainException>(
            () => ConsolidacaoDiaria.Criar(Ontem, 100m, -1m, 1, Hoje, ConsolidadoEm));

        Assert.Contains("débitos", excecao.Message);
    }

    [Fact]
    public void Deve_rejeitar_totais_com_mais_de_duas_casas_decimais()
    {
        var excecaoCredito = Assert.Throws<DomainException>(
            () => ConsolidacaoDiaria.Criar(Ontem, 10.999m, 0m, 1, Hoje, ConsolidadoEm));
        var excecaoDebito = Assert.Throws<DomainException>(
            () => ConsolidacaoDiaria.Criar(Ontem, 0m, 10.999m, 1, Hoje, ConsolidadoEm));

        Assert.Contains("duas casas decimais", excecaoCredito.Message);
        Assert.Contains("duas casas decimais", excecaoDebito.Message);
    }

    [Fact]
    public void Deve_rejeitar_consolidacao_de_D0()
    {
        var excecao = Assert.Throws<DomainException>(
            () => ConsolidacaoDiaria.Criar(Hoje, 100m, 0m, 1, Hoje, ConsolidadoEm));

        Assert.Contains("hoje", excecao.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Deve_rejeitar_consolidacao_de_data_futura()
    {
        var dataFutura = Hoje.AddDays(1);

        var excecao = Assert.Throws<DomainException>(
            () => ConsolidacaoDiaria.Criar(dataFutura, 100m, 0m, 1, Hoje, ConsolidadoEm));

        Assert.Contains("hoje", excecao.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Deve_aceitar_consolidacao_de_data_anterior()
    {
        var dataAnterior = Hoje.AddDays(-30);

        var consolidacao = ConsolidacaoDiaria.Criar(dataAnterior, 100m, 0m, 1, Hoje, ConsolidadoEm);

        Assert.Equal(dataAnterior, consolidacao.Data);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Deve_rejeitar_watermark_menor_ou_igual_a_zero(long watermarkInvalido)
    {
        var excecao = Assert.Throws<DomainException>(
            () => ConsolidacaoDiaria.Criar(Ontem, 100m, 0m, watermarkInvalido, Hoje, ConsolidadoEm));

        Assert.Contains("lançamento consolidado", excecao.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Reconstruir_deve_rejeitar_saldo_inconsistente_com_os_totais()
    {
        var excecao = Assert.Throws<DomainException>(
            () => ConsolidacaoDiaria.Reconstruir(Ontem, 1000m, 200m, saldo: 999m, 1, ConsolidadoEm));

        Assert.Contains("saldo", excecao.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Reconstruir_deve_aceitar_saldo_consistente_com_os_totais()
    {
        var consolidacao = ConsolidacaoDiaria.Reconstruir(Ontem, 1000m, 200m, saldo: 800m, 1, ConsolidadoEm);

        Assert.Equal(800m, consolidacao.Saldo);
    }
}
