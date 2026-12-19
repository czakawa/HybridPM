using System.Text.Json;
using HybridPM.Core;
using HybridPM.Web.Infrastructure;
using HybridPM.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace HybridPM.Web.Controllers;

public class SprintsController(AppDbContext db, AccessService access, SprintService sprints, WorkItemService items) : ProjectController(db, access)
{
    public async Task<IActionResult> Index(Guid id, Guid? phaseId)
    {
        var (g, _) = await OpenAsync(id, "sprints");
        var agile = g.Phases.Where(p => p.Mode == PhaseMode.Agile).ToList();
        var phase = agile.FirstOrDefault(p => p.Id == phaseId) ?? agile.FirstOrDefault(p => p.Status == PhaseStatus.Active) ?? agile.FirstOrDefault();
        if (phase is null) return View(new SprintsPage(g, null, null, [], null, null, [], "null"));
        var active = phase.Sprints.FirstOrDefault(s => s.Status == SprintStatus.Active);
        var closed = phase.Sprints.Where(s => s.Status == SprintStatus.Closed).OrderBy(s => s.Number).ToList();
        var shown = active ?? closed.LastOrDefault();
        var forecast = PlanningService.Forecast(g, phase);
        var chart = new
        {
            burndown = shown is null ? null : new
            {
                title = $"Sprint {shown.Number}",
                points = SprintService.Burndown(g, shown).Select((p, i) => new { label = i == 0 ? "start" : p.Day.ToString("dd.MM"), p.Ideal, p.Remaining })
            },
            velocity = closed.Select(s => new { label = $"S{s.Number}", s.CommittedPoints, s.CompletedPoints }),
            average = Math.Round(forecast.Forecast.Velocity, 1)
        };
        return View(new SprintsPage(g, phase, forecast, [.. g.Items.Where(i => i.PhaseId == phase.Id && i.Type == WorkItemType.Epic)],
            phase.Sprints.FirstOrDefault(s => s.Status == SprintStatus.Planned), active, closed, JsonSerializer.Serialize(chart, JsonSerializerOptions.Web)));
    }

    [HttpPost]
    public async Task<IActionResult> AddItem(Guid id, Guid phaseId, WorkItemType type, string title, int? points, Guid? epicId)
    {
        EnsureValid();
        await items.CreateAsync(phaseId, type, title, type == WorkItemType.Epic ? null : epicId, points: points);
        return Done("Dodano do backlogu.", nameof(Index), new { id, phaseId });
    }

    [HttpPost]
    public async Task<IActionResult> Arrange(Guid id, Guid phaseId, Guid itemId, Guid? sprintId, int index)
    {
        EnsureValid();
        await sprints.ArrangeAsync(phaseId, itemId, sprintId, index);
        return Json(new { ok = true });
    }

    [HttpPost]
    public async Task<IActionResult> Create(Guid id, Guid phaseId, string? goal, DateOnly? start)
    {
        EnsureValid();
        await sprints.CreateAsync(phaseId, goal, start);
        return Done("Zaplanowano sprint. Przeciągnij do niego elementy backlogu.", nameof(Index), new { id, phaseId });
    }

    [HttpPost]
    public async Task<IActionResult> Start(Guid id, Guid phaseId, Guid sprintId)
    {
        await sprints.StartAsync(sprintId);
        return Done("Sprint rozpoczęty.", nameof(Index), new { id, phaseId });
    }

    [HttpPost]
    public async Task<IActionResult> Delete(Guid id, Guid phaseId, Guid sprintId)
    {
        await sprints.DeleteAsync(sprintId);
        return Done("Usunięto sprint.", nameof(Index), new { id, phaseId });
    }

    [HttpPost]
    public async Task<IActionResult> Close(Guid id, Guid phaseId, Guid sprintId)
    {
        var r = await sprints.CloseAsync(sprintId);
        TempData["CloseResult"] = JsonSerializer.Serialize(r);
        return RedirectToAction(nameof(Index), new { id, phaseId });
    }
}
