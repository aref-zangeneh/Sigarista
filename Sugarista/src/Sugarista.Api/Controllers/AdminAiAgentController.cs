using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Sugarista.Api.Authorization;
using Sugarista.Application.AiAgent;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Api.Controllers;

/// <summary>
/// Standalone AI Agent Hub controller.
/// Completely separated from Site Settings, with strict RBAC + dynamic
/// per-section policy control + mandatory user approval for every write action.
/// </summary>
[Authorize]
[Route("api/admin/ai-agent")]
public class AdminAiAgentController : ApiControllerBase
{
    private readonly IAiAgentService _aiAgentService;

    public AdminAiAgentController(IAiAgentService aiAgentService)
    {
        _aiAgentService = aiAgentService;
    }

    [HttpGet("status")]
    [RequireAnyPermission(
        AdminPermissions.AiAgent.Use,
        AdminPermissions.AiAgent.Manage,
        AdminPermissions.AiAgent.ViewLogs)]
    public async Task<ActionResult<AiAgentQuickStatusDto>> GetStatus(CancellationToken cancellationToken)
    {
        return Ok(await _aiAgentService.GetQuickStatusAsync(cancellationToken));
    }

    [HttpGet("settings")]
    [RequirePermission(AdminPermissions.AiAgent.Manage)]
    public async Task<ActionResult<AiAgentSettingsDto>> GetSettings(CancellationToken cancellationToken)
    {
        return Ok(await _aiAgentService.GetSettingsAsync(cancellationToken));
    }

    [HttpPut("settings")]
    [RequirePermission(AdminPermissions.AiAgent.Manage)]
    public async Task<ActionResult<AiAgentSettingsDto>> UpdateSettings(
        [FromBody] UpdateAiAgentSettingsRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await _aiAgentService.UpdateSettingsAsync(request, cancellationToken));
        }
        catch (DomainException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("proxy-toggle")]
    [RequirePermission(AdminPermissions.AiAgent.Manage)]
    public async Task<ActionResult<AiAgentSettingsDto>> ToggleProxy(
        [FromBody] ToggleAiProxyRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await _aiAgentService.ToggleProxyAsync(request.ProxyEnabled, cancellationToken));
        }
        catch (DomainException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("test")]
    [RequirePermission(AdminPermissions.AiAgent.Manage)]
    public async Task<ActionResult<AiAgentConnectionTestResultDto>> TestConnection(CancellationToken cancellationToken)
    {
        return Ok(await _aiAgentService.TestConnectionAsync(cancellationToken));
    }

    [HttpPost("chat")]
    [RequirePermission(AdminPermissions.AiAgent.Use)]
    public async Task<ActionResult<AiAgentChatResponseDto>> Chat(
        [FromBody] AiAgentChatRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await _aiAgentService.ChatAsync(request, cancellationToken));
        }
        catch (DomainException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("proposals")]
    [RequirePermission(AdminPermissions.AiAgent.Use)]
    public async Task<ActionResult<IReadOnlyList<AiAgentPendingProposalDto>>> GetProposals(
        CancellationToken cancellationToken)
    {
        return Ok(await _aiAgentService.ListPendingProposalsAsync(cancellationToken));
    }

    [HttpPost("proposals/{proposalId:guid}/approve")]
    [RequirePermission(AdminPermissions.AiAgent.Use)]
    public async Task<ActionResult<AiAgentProposalDecisionResultDto>> ApproveProposal(
        Guid proposalId,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await _aiAgentService.ApproveProposalAsync(proposalId, cancellationToken));
        }
        catch (DomainException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("proposals/{proposalId:guid}/reject")]
    [RequirePermission(AdminPermissions.AiAgent.Use)]
    public async Task<ActionResult<AiAgentProposalDecisionResultDto>> RejectProposal(
        Guid proposalId,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await _aiAgentService.RejectProposalAsync(proposalId, cancellationToken));
        }
        catch (DomainException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("logs")]
    [RequireAnyPermission(AdminPermissions.AiAgent.ViewLogs, AdminPermissions.AiAgent.Manage)]
    public ActionResult<IReadOnlyList<AiAgentAuditEntryDto>> GetLogs([FromQuery] int limit = 100)
    {
        return Ok(_aiAgentService.GetAuditLogs(limit));
    }
}
