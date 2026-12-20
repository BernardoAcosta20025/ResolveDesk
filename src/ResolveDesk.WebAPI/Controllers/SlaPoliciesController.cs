using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ResolveDesk.Application.DTOs.SlaPolicies;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.WebAPI.Authorization;

namespace ResolveDesk.WebAPI.Controllers;

[ApiController]
[Route("api/sla-policies")]
public sealed class SlaPoliciesController : ControllerBase
{
    private readonly ISlaPolicyService _slaPolicyService;

    public SlaPoliciesController(ISlaPolicyService slaPolicyService)
    {
        _slaPolicyService = slaPolicyService ?? throw new ArgumentNullException(nameof(slaPolicyService));
    }

    [HttpGet]
    [Authorize(Policy = AuthorizationPolicies.AuthenticatedUser)]
    [ProducesResponseType<IReadOnlyList<SlaPolicyDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<SlaPolicyDto>>> GetAll(
        CancellationToken cancellationToken = default)
    {
        var policies = await _slaPolicyService.GetAllAsync(cancellationToken);
        return Ok(policies);
    }

    [HttpGet("{id:int}")]
    [Authorize(Policy = AuthorizationPolicies.AuthenticatedUser)]
    [ProducesResponseType<SlaPolicyDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SlaPolicyDto>> GetById(
        int id,
        CancellationToken cancellationToken = default)
    {
        var policy = await _slaPolicyService.GetByIdAsync(id, cancellationToken);
        return Ok(policy);
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = AuthorizationPolicies.AdminOnly)]
    [ProducesResponseType<SlaPolicyDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SlaPolicyDto>> Update(
        int id,
        [FromBody] UpdateSlaPolicyRequest request,
        CancellationToken cancellationToken = default)
    {
        var updated = await _slaPolicyService.UpdateAsync(id, request, cancellationToken);
        return Ok(updated);
    }

    [HttpPatch("{id:int}/status")]
    [Authorize(Policy = AuthorizationPolicies.AdminOnly)]
    [ProducesResponseType<SlaPolicyDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SlaPolicyDto>> UpdateStatus(
        int id,
        [FromBody] UpdateSlaPolicyStatusRequest request,
        CancellationToken cancellationToken = default)
    {
        var updated = await _slaPolicyService.UpdateStatusAsync(id, request, cancellationToken);
        return Ok(updated);
    }
}
