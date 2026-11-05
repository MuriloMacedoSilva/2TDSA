using Clyvo.AI.Api.DTOs;
using Clyvo.AI.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Clyvo.AI.Api.Controllers;

[ApiController]
[Route("api/v1/ai")]
public sealed class AiController(AiService aiService) : ControllerBase
{
    /// <summary>
    /// Generates an informational answer from structured veterinary context.
    /// </summary>
    [HttpPost("chat")]
    [ProducesResponseType<AiResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status502BadGateway)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status504GatewayTimeout)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<AiResponse>> Chat(
        [FromBody] AiRequest request,
        CancellationToken cancellationToken)
    {
        var response = await aiService.ChatAsync(request, cancellationToken);
        return Ok(response);
    }
}
