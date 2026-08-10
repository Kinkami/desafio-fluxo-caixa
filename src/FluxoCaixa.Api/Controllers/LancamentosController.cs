using FluxoCaixa.Application.Lancamentos;
using Microsoft.AspNetCore.Mvc;

namespace FluxoCaixa.Api.Controllers;

[ApiController]
[Route("api/lancamentos")]
public sealed class LancamentosController(LancamentoService lancamentoService) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType(typeof(LancamentoResponse), StatusCodes.Status201Created)]
    public async Task<ActionResult<LancamentoResponse>> Criar(CriarLancamentoRequest request, CancellationToken cancellationToken)
    {
        var response = await lancamentoService.CriarAsync(request, cancellationToken);
        return CreatedAtAction(nameof(ObterPorId), new { id = response.Id }, response);
    }

    [HttpGet("{id:long}")]
    [ProducesResponseType(typeof(LancamentoResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<LancamentoResponse>> ObterPorId(long id, CancellationToken cancellationToken)
    {
        var response = await lancamentoService.ObterPorIdAsync(id, cancellationToken);
        return response is null ? NotFound() : Ok(response);
    }

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<LancamentoResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<LancamentoResponse>>> ListarPorData([FromQuery] DateOnly? data, CancellationToken cancellationToken)
    {
        if (data is null)
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Requisição inválida",
                detail: "O parâmetro 'data' é obrigatório.");
        }

        var response = await lancamentoService.ListarPorDataAsync(data.Value, cancellationToken);
        return Ok(response);
    }
}
