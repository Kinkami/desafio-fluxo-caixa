using FluxoCaixa.Application.Consolidacoes;
using Microsoft.AspNetCore.Mvc;

namespace FluxoCaixa.Api.Controllers;

[ApiController]
[Route("api/consolidacoes")]
public sealed class ConsolidacoesController(ConsolidacaoService consolidacaoService) : ControllerBase
{
    [HttpGet("pendentes")]
    [ProducesResponseType(typeof(IReadOnlyList<DateOnly>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<DateOnly>>> ListarPendentes(CancellationToken cancellationToken)
    {
        var pendentes = await consolidacaoService.ListarDatasPendentesAsync(cancellationToken);
        return Ok(pendentes);
    }

    [HttpPost("{data}")]
    [ProducesResponseType(typeof(ConsolidacaoResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ConsolidacaoResponse>> Consolidar(DateOnly data, CancellationToken cancellationToken)
    {
        var response = await consolidacaoService.ConsolidarAsync(data, cancellationToken);
        return Ok(response);
    }

    [HttpGet("{data}")]
    [ProducesResponseType(typeof(ConsolidacaoResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ConsolidacaoResponse>> ObterPorData(DateOnly data, CancellationToken cancellationToken)
    {
        var response = await consolidacaoService.ObterPorDataAsync(data, cancellationToken);
        return response is null ? NotFound() : Ok(response);
    }
}
