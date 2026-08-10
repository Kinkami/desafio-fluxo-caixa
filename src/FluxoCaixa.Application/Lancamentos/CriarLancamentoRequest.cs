using FluxoCaixa.Domain.Enums;

namespace FluxoCaixa.Application.Lancamentos;

public sealed record CriarLancamentoRequest(DateOnly Data, decimal Valor, TipoLancamento Tipo);
