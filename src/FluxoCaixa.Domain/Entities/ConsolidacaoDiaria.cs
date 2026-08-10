using FluxoCaixa.Domain.Exceptions;

namespace FluxoCaixa.Domain.Entities;

/// <summary>
/// Representa exclusivamente uma consolidação diária concluída com sucesso. Sua identidade
/// natural é a própria Data — não possui Id artificial. Não existe estado "Pendente" ou "Erro"
/// persistido: a ausência de registro para uma data significa apenas que ela nunca foi consolidada
/// com sucesso.
/// </summary>
public sealed class ConsolidacaoDiaria
{
    public DateOnly Data { get; }
    public decimal TotalCreditos { get; }
    public decimal TotalDebitos { get; }
    public decimal Saldo { get; }
    public long UltimoLancamentoIdConsolidado { get; }
    public DateTimeOffset ConsolidadoEm { get; }

    private ConsolidacaoDiaria(
        DateOnly data,
        decimal totalCreditos,
        decimal totalDebitos,
        decimal saldo,
        long ultimoLancamentoIdConsolidado,
        DateTimeOffset consolidadoEm)
    {
        Data = data;
        TotalCreditos = totalCreditos;
        TotalDebitos = totalDebitos;
        Saldo = saldo;
        UltimoLancamentoIdConsolidado = ultimoLancamentoIdConsolidado;
        ConsolidadoEm = consolidadoEm;
    }

    /// <summary>
    /// Cria uma nova consolidação. O Saldo é sempre calculado internamente a partir dos totais
    /// da própria data — não existe saldo anterior, inicial ou acumulado entre dias. O chamador
    /// (Application) fornece a data local de referência ("hoje") e o instante da consolidação em
    /// UTC, pois o Domain não acessa relógio nem TimeProvider.
    /// </summary>
    public static ConsolidacaoDiaria Criar(
        DateOnly data,
        decimal totalCreditos,
        decimal totalDebitos,
        long ultimoLancamentoIdConsolidado,
        DateOnly hoje,
        DateTimeOffset consolidadoEm)
    {
        ValidarTotais(totalCreditos, totalDebitos);
        ValidarWatermark(ultimoLancamentoIdConsolidado);
        ValidarData(data, hoje);

        var saldo = totalCreditos - totalDebitos;

        return new ConsolidacaoDiaria(data, totalCreditos, totalDebitos, saldo, ultimoLancamentoIdConsolidado, consolidadoEm);
    }

    /// <summary>
    /// Reconstrói uma consolidação já persistida a partir dos dados armazenados, validando que o
    /// saldo carregado permanece coerente com os totais (Saldo == TotalCreditos - TotalDebitos).
    /// </summary>
    public static ConsolidacaoDiaria Reconstruir(
        DateOnly data,
        decimal totalCreditos,
        decimal totalDebitos,
        decimal saldo,
        long ultimoLancamentoIdConsolidado,
        DateTimeOffset consolidadoEm)
    {
        ValidarTotais(totalCreditos, totalDebitos);
        ValidarWatermark(ultimoLancamentoIdConsolidado);
        ValidarSaldoConsistente(totalCreditos, totalDebitos, saldo);

        return new ConsolidacaoDiaria(data, totalCreditos, totalDebitos, saldo, ultimoLancamentoIdConsolidado, consolidadoEm);
    }

    private static void ValidarTotais(decimal totalCreditos, decimal totalDebitos)
    {
        if (totalCreditos < 0)
        {
            throw new DomainException("O total de créditos não pode ser negativo.");
        }

        if (totalDebitos < 0)
        {
            throw new DomainException("O total de débitos não pode ser negativo.");
        }

        if (Math.Round(totalCreditos, 2, MidpointRounding.AwayFromZero) != totalCreditos)
        {
            throw new DomainException("O total de créditos deve possuir no máximo duas casas decimais.");
        }

        if (Math.Round(totalDebitos, 2, MidpointRounding.AwayFromZero) != totalDebitos)
        {
            throw new DomainException("O total de débitos deve possuir no máximo duas casas decimais.");
        }
    }

    private static void ValidarWatermark(long ultimoLancamentoIdConsolidado)
    {
        if (ultimoLancamentoIdConsolidado <= 0)
        {
            throw new DomainException("O último lançamento consolidado deve referenciar um Id de lançamento válido.");
        }
    }

    private static void ValidarData(DateOnly data, DateOnly hoje)
    {
        if (data >= hoje)
        {
            throw new DomainException("Somente datas anteriores a hoje podem ser consolidadas.");
        }
    }

    private static void ValidarSaldoConsistente(decimal totalCreditos, decimal totalDebitos, decimal saldo)
    {
        if (totalCreditos - totalDebitos != saldo)
        {
            throw new DomainException("O saldo persistido é inconsistente com os totais de créditos e débitos.");
        }
    }
}
