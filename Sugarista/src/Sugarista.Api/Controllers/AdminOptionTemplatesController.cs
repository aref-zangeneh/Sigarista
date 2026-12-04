using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Sugarista.Api.Authorization;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.OptionTemplates;
using Sugarista.Application.OptionTemplates.Commands.ApplyOptionGroupTemplate;
using Sugarista.Application.OptionTemplates.Commands.DeleteOptionGroupTemplate;
using Sugarista.Application.OptionTemplates.Commands.DuplicateOptionGroupTemplate;
using Sugarista.Application.OptionTemplates.Commands.UpsertOptionGroupTemplate;
using Sugarista.Application.OptionTemplates.Queries.GetOptionGroupTemplates;
using Sugarista.Domain.Constants;

namespace Sugarista.Api.Controllers;

[Authorize]
[Route("api/admin/option-templates")]
public class AdminOptionTemplatesController : ApiControllerBase
{
    private readonly IApplicationDbContext _dbContext;

    public AdminOptionTemplatesController(IApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }
    [HttpGet]
    [RequirePermission(AdminPermissions.OptionTemplates.View)]
    public async Task<ActionResult<OptionGroupTemplatesResponseDto>> Get(CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(new GetOptionGroupTemplatesQuery(), cancellationToken));
    }

    [HttpPost]
    [RequirePermission(AdminPermissions.OptionTemplates.Create)]
    public async Task<ActionResult<Guid>> Create(
        [FromBody] UpsertOptionGroupTemplateCommand command,
        CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(command with { Id = null }, cancellationToken));
    }

    [HttpPut("{id:guid}")]
    [RequirePermission(AdminPermissions.OptionTemplates.Update)]
    public async Task<ActionResult<Guid>> Update(
        Guid id,
        [FromBody] UpsertOptionGroupTemplateCommand command,
        CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(command with { Id = id }, cancellationToken));
    }

    [HttpDelete("{id:guid}")]
    [RequirePermission(AdminPermissions.OptionTemplates.Delete)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        await Mediator.Send(new DeleteOptionGroupTemplateCommand(id), cancellationToken);
        return NoContent();
    }

    [HttpPost("{id:guid}/duplicate")]
    [RequirePermission(AdminPermissions.OptionTemplates.Create)]
    public async Task<ActionResult<Guid>> Duplicate(Guid id, CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(new DuplicateOptionGroupTemplateCommand(id), cancellationToken));
    }

    [HttpPost("{id:guid}/apply")]
    [RequirePermission(AdminPermissions.OptionTemplates.Update)]
    public async Task<ActionResult<ApplyOptionGroupTemplateResultDto>> Apply(
        Guid id,
        [FromBody] ApplyOptionGroupTemplateCommand command,
        CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(command with { TemplateId = id }, cancellationToken));
    }

    /// <summary>
    /// Atomically updates DisplayOrder for the given templates and propagates
    /// the new order to all MenuItemOptionGroups linked to those templates.
    /// </summary>
    [HttpPut("reorder")]
    [RequirePermission(AdminPermissions.OptionTemplates.Update)]
    public async Task<ActionResult<ReorderOptionTemplatesResultDto>> Reorder(
        [FromBody] ReorderOptionTemplatesRequest request,
        CancellationToken cancellationToken)
    {
        var orderedIds = (request?.TemplateIds ?? [])
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToList();

        if (orderedIds.Count == 0)
        {
            return BadRequest(new { message = "لیست ترتیب قالب‌ها خالی است." });
        }

        var orderById = orderedIds
            .Select((id, idx) => (id, idx))
            .ToDictionary(x => x.id, x => x.idx);

        var templates = await _dbContext.OptionGroupTemplates
            .Where(t => orderedIds.Contains(t.Id))
            .ToListAsync(cancellationToken);

        foreach (var template in templates)
        {
            if (orderById.TryGetValue(template.Id, out var newOrder))
            {
                template.Update(
                    template.CategoryLabel,
                    template.PersianName,
                    template.EnglishName,
                    template.IsRequired,
                    template.SelectionMode,
                    template.MinSelections,
                    template.MaxSelections,
                    newOrder,
                    template.IsActive);
            }
        }

        var linkedGroups = await _dbContext.MenuItemOptionGroups
            .Where(g => g.SourceTemplateId != null && orderedIds.Contains(g.SourceTemplateId.Value))
            .ToListAsync(cancellationToken);

        foreach (var group in linkedGroups)
        {
            if (group.SourceTemplateId is { } tplId && orderById.TryGetValue(tplId, out var newOrder))
            {
                group.Update(
                    group.PersianName,
                    group.EnglishName,
                    group.IsRequired,
                    group.SelectionMode,
                    group.MinSelections,
                    group.MaxSelections,
                    newOrder,
                    group.IsActive);
            }
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        return Ok(new ReorderOptionTemplatesResultDto(templates.Count, linkedGroups.Count));
    }
}

public record ReorderOptionTemplatesRequest(IReadOnlyList<Guid> TemplateIds);

public record ReorderOptionTemplatesResultDto(int UpdatedTemplates, int SyncedMenuGroups);
