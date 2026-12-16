using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Landing;

namespace Sugarista.Api.Controllers;

/// <summary>Public, unauthenticated payload that renders the landing page.</summary>
[Route("api/landing")]
public class LandingController(IApplicationDbContext dbContext) : ApiControllerBase
{
    [HttpGet]
    public async Task<ActionResult<LandingPageDto>> Get(CancellationToken cancellationToken)
    {
        var row = await dbContext.SiteSettings
            .AsNoTracking()
            .OrderBy(settings => settings.Id)
            .Select(settings => new
            {
                settings.IsLandingEnabled,
                settings.LandingSettingsJson
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return Ok(new LandingPageDto(true, LandingSettingsResolver.CreateDefaults()));
        }

        return Ok(new LandingPageDto(
            row.IsLandingEnabled,
            LandingSettingsResolver.Resolve(row.LandingSettingsJson)));
    }
}
