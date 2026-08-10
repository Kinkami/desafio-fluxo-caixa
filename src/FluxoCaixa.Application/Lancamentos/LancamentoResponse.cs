using FluxoCaixa.Domain.Entities;
using FluxoCaixa.Domain.Enums;

namespace FluxoCaixa.Application.Lancamentos;

public sealed record LancamentoResponse(long Id, DateOnly Data, decimal Valor, TipoLancamento Tipo, DateTimeOffset CriadoEm)
{
    public static LancamentoResponse De(Lancamento lancamento) =>
        new(lancamento.Id, lancamento.Data, lancamento.Valor, lancamento.Tipo, lancamento.CriadoEm);
}
