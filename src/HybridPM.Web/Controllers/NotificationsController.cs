using HybridPM.Core;
using HybridPM.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace HybridPM.Web.Controllers;

public class NotificationsController(NotificationService notifications) : AppController
{
    public async Task<IActionResult> Index() => View(await notifications.LatestAsync());

    [HttpPost]
    public async Task<IActionResult> Read(Guid? id)
    {
        await notifications.MarkReadAsync(id);
        return Done(null, nameof(Index));
    }
}
