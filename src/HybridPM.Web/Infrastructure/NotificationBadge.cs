using HybridPM.Core;
using Microsoft.AspNetCore.Mvc;

namespace HybridPM.Web.Infrastructure;

/// <summary>Liczba nieprzeczytanych powiadomień w menu.</summary>
public class NotificationBadge(NotificationService notifications) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync() => View(await notifications.UnreadCountAsync());
}
