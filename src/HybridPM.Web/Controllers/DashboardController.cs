using HybridPM.Core;
using HybridPM.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HybridPM.Web.Controllers;

public class DashboardController(ReportService reports) : AppController
{
    public async Task<IActionResult> Index() => View(await reports.DashboardAsync());

    [AllowAnonymous, IgnoreAntiforgeryToken]
    public IActionResult Error() => View("Status", 500);

    [AllowAnonymous, IgnoreAntiforgeryToken, Route("/Dashboard/Status/{code:int}")]
    public IActionResult Status(int code) => View("Status", code);
}
