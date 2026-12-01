using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Sugarista.Api.Authorization;
using Sugarista.Api.Services;
using Sugarista.Domain.Constants;

namespace Sugarista.Api.Controllers;

[Authorize]
[Route("api/admin/live-visitors")]
public class AdminLiveVisitorsController : ApiControllerBase
{
    private readonly LiveVisitorPresenceStore _store;

    public AdminLiveVisitorsController(LiveVisitorPresenceStore store)
    {
        _store = store;
    }

    [HttpGet]
    [RequirePermission(AdminPermissions.Dashboard.View)]
    public ActionResult<LiveVisitorsSnapshotDto> GetLiveVisitors()
    {
        return Ok(_store.GetSnapshot());
    }
}
