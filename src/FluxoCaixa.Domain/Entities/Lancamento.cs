using FluxoCaixa.Domain.Enums;
using FluxoCaixa.Domain.Exceptions;

namespace FluxoCaixa.Domain.Entities;

public sealed class Lancamento
{
    public long Id { get; }
    public DateOnly Data { get; }
    public decimal Valor { get; }
    public TipoLancamento Tipo { get; }
    public DateTimeOffset CriadoEm { get; }

    private Lancamento(long id, DateOnly data, decimal valor, TipoLancamento tipo, DateTimeOffset criadoEm)
    {
        Id = id;
        Data = data;
        Valor = valor;
        Tipo = tipo;
        CriadoEm = criadoEm;
    }

    /// <summary>
    /// Cria um novo lançamento. O chamador (Application) fornece a data local de referência
    /// ("hoje") e o instante de criação em UTC, pois o Domain não acessa relógio nem TimeProvider.
    /// </summary>
    public static Lancamento Criar(DateOnly data, decimal valor, TipoLancamento tipo, DateOnly hoje, DateTimeOffset criadoEm)
    {
        ValidarValor(valor);
        ValidarTipo(tipo);
        ValidarData(data, hoje);

        return new Lancamento(id: 0, data, valor, tipo, criadoEm);
    }

    /// <summary>
    /// Reconstrói um lançamento já persistido a partir dos dados armazenados.
    /// </summary>
    public static Lancamento Reconstruir(long id, DateOnly data, decimal valor, TipoLancamento tipo, DateTimeOffset criadoEm)
    {
        ValidarValor(valor);
        ValidarTipo(tipo);

        return new Lancamento(id, data, valor, tipo, criadoEm);
    }

    private static void ValidarValor(decimal valor)
    {
        if (valor <= 0)
        {
            throw new DomainException("O valor do lançamento deve ser maior que zero.");
        }

        if (Math.Round(valor, 2, MidpointRounding.AwayFromZero) != valor)
        {
            throw new DomainException("O valor do lançamento deve possuir no máximo duas casas decimais.");
        }
    }

    private static void ValidarTipo(TipoLancamento tipo)
    {
        if (tipo is not TipoLancamento.Credito and not TipoLancamento.Debito)
        {
            throw new DomainException("O tipo do lançamento é inválido.");
        }
    }

    private static void ValidarData(DateOnly data, DateOnly hoje)
    {
        if (data > hoje)
        {
            throw new DomainException("A data do lançamento não pode ser futura.");
        }
    }
}
