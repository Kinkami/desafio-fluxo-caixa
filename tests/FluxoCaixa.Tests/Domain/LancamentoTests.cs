using FluxoCaixa.Domain.Entities;
using FluxoCaixa.Domain.Enums;
using FluxoCaixa.Domain.Exceptions;

namespace FluxoCaixa.Tests.Domain;

public class LancamentoTests
{
    private static readonly DateOnly Hoje = new(2026, 8, 7);
    private static readonly DateTimeOffset CriadoEm = new(2026, 8, 7, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Deve_criar_lancamento_valido()
    {
        var lancamento = Lancamento.Criar(Hoje, 100m, TipoLancamento.Credito, Hoje, CriadoEm);

        Assert.Equal(Hoje, lancamento.Data);
        Assert.Equal(100m, lancamento.Valor);
        Assert.Equal(TipoLancamento.Credito, lancamento.Tipo);
        Assert.Equal(CriadoEm, lancamento.CriadoEm);
    }

    [Fact]
    public void Deve_criar_lancamento_de_credito()
    {
        var lancamento = Lancamento.Criar(Hoje, 50m, TipoLancamento.Credito, Hoje, CriadoEm);

        Assert.Equal(TipoLancamento.Credito, lancamento.Tipo);
    }

    [Fact]
    public void Deve_criar_lancamento_de_debito()
    {
        var lancamento = Lancamento.Criar(Hoje, 50m, TipoLancamento.Debito, Hoje, CriadoEm);

        Assert.Equal(TipoLancamento.Debito, lancamento.Tipo);
    }

    [Fact]
    public void Deve_rejeitar_valor_zero()
    {
        var excecao = Assert.Throws<DomainException>(
            () => Lancamento.Criar(Hoje, 0m, TipoLancamento.Credito, Hoje, CriadoEm));

        Assert.Contains("maior que zero", excecao.Message);
    }

    [Fact]
    public void Deve_rejeitar_valor_negativo()
    {
        var excecao = Assert.Throws<DomainException>(
            () => Lancamento.Criar(Hoje, -10m, TipoLancamento.Credito, Hoje, CriadoEm));

        Assert.Contains("maior que zero", excecao.Message);
    }

    [Fact]
    public void Deve_rejeitar_valor_com_mais_de_duas_casas_decimais()
    {
        var excecao = Assert.Throws<DomainException>(
            () => Lancamento.Criar(Hoje, 10.999m, TipoLancamento.Credito, Hoje, CriadoEm));

        Assert.Contains("duas casas decimais", excecao.Message);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(10.5)]
    [InlineData(150.75)]
    public void Deve_aceitar_valor_com_ate_duas_casas_decimais(decimal valor)
    {
        var lancamento = Lancamento.Criar(Hoje, valor, TipoLancamento.Credito, Hoje, CriadoEm);

        Assert.Equal(valor, lancamento.Valor);
    }

    [Fact]
    public void Deve_rejeitar_lancamento_com_data_futura()
    {
        var dataFutura = Hoje.AddDays(1);

        var excecao = Assert.Throws<DomainException>(
            () => Lancamento.Criar(dataFutura, 10m, TipoLancamento.Credito, Hoje, CriadoEm));

        Assert.Contains("futura", excecao.Message);
    }

    [Fact]
    public void Deve_aceitar_lancamento_com_data_de_hoje()
    {
        var lancamento = Lancamento.Criar(Hoje, 10m, TipoLancamento.Credito, Hoje, CriadoEm);

        Assert.Equal(Hoje, lancamento.Data);
    }

    [Fact]
    public void Deve_aceitar_lancamento_retroativo()
    {
        var dataRetroativa = Hoje.AddDays(-30);

        var lancamento = Lancamento.Criar(dataRetroativa, 10m, TipoLancamento.Credito, Hoje, CriadoEm);

        Assert.Equal(dataRetroativa, lancamento.Data);
    }

    [Fact]
    public void Deve_rejeitar_tipo_de_lancamento_fora_do_enum_ao_criar()
    {
        var tipoInvalido = (TipoLancamento)999;

        var excecao = Assert.Throws<DomainException>(
            () => Lancamento.Criar(Hoje, 10m, tipoInvalido, Hoje, CriadoEm));

        Assert.Contains("tipo", excecao.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Deve_rejeitar_tipo_de_lancamento_fora_do_enum_ao_reconstruir()
    {
        var tipoInvalido = (TipoLancamento)999;

        var excecao = Assert.Throws<DomainException>(
            () => Lancamento.Reconstruir(1, Hoje, 10m, tipoInvalido, CriadoEm));

        Assert.Contains("tipo", excecao.Message, StringComparison.OrdinalIgnoreCase);
    }
}
