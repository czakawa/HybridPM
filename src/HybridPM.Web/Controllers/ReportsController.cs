using System.Text.Json;
using HybridPM.Core;
using HybridPM.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace HybridPM.Web.Controllers;

/// <summary>
/// Raport projektu albo jednej fazy jako strona do druku. Plik PDF zapisuje przeglądarka
/// („Drukuj” → „Zapisz jako PDF”), więc nie potrzeba dodatkowej biblioteki ani dostępu do internetu.
/// </summary>
public class ReportsController(ProjectReportService reports) : AppController
{
    public async Task<IActionResult> Project(Guid id, Guid? phaseId)
    {
        var r = await reports.BuildAsync(id, phaseId);
        var chart = new
        {
            budget = r.Costs.Budget, reserve = r.Costs.Reserve,
            phases = r.Phases.Select(p => new { name = p.Phase.Name, planned = p.Cost.Planned - p.Cost.Incurred, incurred = p.Cost.Incurred, reserve = p.Cost.Reserve }),
            curve = r.SinglePhase ? [] : r.Costs.Curve.Select(c => new { day = c.Day.Pl(), planned = c.Planned, incurred = c.Incurred }).ToArray()
        };
        ViewData["ChartJson"] = JsonSerializer.Serialize(chart, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        return View(r);
    }
}
