using HybridPM.Core;
using HybridPM.Planning;
using HybridPM.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace HybridPM.Web.Controllers;

/// <summary>Widok wzorowany na MS Project: tabela zadań i wykres Gantta obok siebie.</summary>
public class ScheduleController(AppDbContext db, AccessService access, PlanningService planning, WorkItemService items) : ProjectController(db, access)
{
    public sealed record EditRequest(Guid Id, string? Title, int? Duration, DateOnly? Start, DateOnly? Finish, bool ClearConstraint, int? Percent, double? Hours, string? Predecessors);
    public sealed record LinkRequest(Guid From, Guid To, DependencyType Type);

    public async Task<IActionResult> Index(Guid id)
    {
        var (g, _) = await OpenAsync(id, "schedule");
        return View(g.Project);
    }

    public async Task<IActionResult> Data(Guid id)
    {
        var (g, nav) = await OpenAsync(id, "schedule");
        var baseline = await planning.LatestBaselineAsync(id);
        var planned = baseline?.Items.ToDictionary(b => b.WorkItemId) ?? [];
        var numbers = g.Items.ToDictionary(i => i.Id, i => i.Number);
        var predecessors = g.Links.ToLookup(l => l.SuccessorId);
        var tasks = new List<object>();

        foreach (var phase in g.Phases)
        {
            var dates = g.Dates(phase);
            tasks.Add(new
            {
                id = $"phase-{phase.Id}", kind = "phase", text = phase.Name, wbs = (phase.Position + 1).ToString(), parent = "0", open = true, mode = Display.Css(phase.Mode),
                type = "project", start_date = (dates?.Start ?? g.Project.StartDate).Iso(), end_date = (dates?.Finish ?? g.Project.StartDate).AddDays(1).Iso(),
                startText = dates?.Start.Pl() ?? "", finishText = dates?.Finish.Pl() ?? "", days = dates is { } d ? g.Calendar.CountWorkdays(d.Start, d.Finish) : (int?)null,
                percent = (int)Math.Round(100 * g.Progress(phase)), progress = g.Progress(phase), phaseId = phase.Id
            });
            foreach (var (item, wbs, _) in g.Outline(phase))
            {
                var block = item.Type == WorkItemType.AgileBlock;
                var summary = g.IsSummary(item);
                var start = item.PlannedStart ?? g.Project.StartDate;
                var finish = item.PlannedFinish ?? start;
                var percent = block ? (int)Math.Round(100 * g.Progress(phase)) : item.PercentComplete;
                planned.TryGetValue(item.Id, out var b);
                tasks.Add(new
                {
                    id = item.Id.ToString(), kind = block ? "block" : summary ? "summary" : item.Type == WorkItemType.Milestone ? "milestone" : "task",
                    number = item.Number, text = item.Title, wbs, parent = item.ParentId?.ToString() ?? $"phase-{phase.Id}", open = true, mode = Display.Css(phase.Mode),
                    type = item.Type == WorkItemType.Milestone ? "milestone" : summary ? "project" : "task",
                    // Kamień milowy leży na końcu dnia, w którym przypada.
                    start_date = (item.Type == WorkItemType.Milestone ? finish.AddDays(1) : start).Iso(), end_date = finish.AddDays(1).Iso(),
                    startText = start.Pl(), finishText = finish.Pl(), days = item.DurationDays, percent, progress = percent / 100d, hours = item.EstimateHours,
                    pred = string.Join("; ", predecessors[item.Id].OrderBy(l => numbers[l.PredecessorId]).Select(l => PredecessorParser.Format(numbers[l.PredecessorId], l.Type, l.LagDays))),
                    slack = item.TotalFloat, critical = item.IsCritical, constraint = item.ConstraintDate is not null, started = item.ActualStart is not null, phaseId = phase.Id,
                    baseStart = b?.StartDate.Iso(), baseFinish = b?.FinishDate.AddDays(1).Iso()
                });
                if (block)
                {
                    var n = 0;
                    foreach (var s in PlanningService.SprintBars(g, phase))
                        tasks.Add(new
                        {
                            id = $"sprint-{phase.Id}-{++n}", kind = "sprint", state = s.State, text = s.Name, wbs = $"{wbs}.{n}", parent = item.Id.ToString(), open = false, mode = "agile", type = "task",
                            start_date = s.Start.Iso(), end_date = s.Finish.AddDays(1).Iso(), startText = s.Start.Pl(), finishText = s.Finish.Pl(),
                            days = g.Calendar.CountWorkdays(s.Start, s.Finish), percent = (int?)null, progress = 0d, phaseId = phase.Id
                        });
                }
            }
        }
        var p = g.Project;
        return Json(new
        {
            tasks, path = CriticalPath(g),
            links = g.Links.Where(l => numbers.ContainsKey(l.PredecessorId)).Select(l => new
            {
                id = l.Id.ToString(), source = l.PredecessorId.ToString(), target = l.SuccessorId.ToString(), type = ((int)l.Type).ToString(), lag = l.LagDays,
                critical = g.Items.First(i => i.Id == l.PredecessorId).IsCritical && g.Items.First(i => i.Id == l.SuccessorId).IsCritical
            }),
            info = new
            {
                expected = p.ExpectedFinish.Pl(), optimistic = p.OptimisticFinish.Pl(), pessimistic = p.PessimisticFinish.Pl(), baseline = baseline?.ProjectFinish.Pl(), baselineName = baseline?.Name,
                delay = baseline?.ProjectFinish is { } bf && p.ExpectedFinish is { } ef ? ef >= bf ? g.Calendar.CountWorkdays(bf.AddDays(1), ef) : -g.Calendar.CountWorkdays(ef.AddDays(1), bf) : (int?)null,
                deadline = p.Deadline?.Iso(), today = p.Today.Iso(), canEdit = nav.CanManage,
                warnings = g.Phases.Where(x => x.Mode == PhaseMode.Agile && x.Status != PhaseStatus.Completed).Select(x => (x.Name, PlanningService.Forecast(g, x).Warning)).Where(x => x.Warning is not null).Select(x => $"{x.Name}: {x.Warning}")
            }
        });
    }

    /// <summary>Kroki ścieżki krytycznej z powodem oraz kroki prawie krytyczne (zapas 1–3 dni robocze).</summary>
    private static object CriticalPath(ProjectGraph g)
    {
        object Step(CriticalStep s) => new
        {
            id = s.Item.Id, number = s.Item.Number, title = s.Item.Title, phase = s.Phase.Name, mode = Display.Css(s.Phase.Mode), milestone = s.Item.Type == WorkItemType.Milestone,
            start = s.Item.PlannedStart.Pl(), finish = s.Item.PlannedFinish.Pl(), days = s.Item.DurationDays, slack = s.Item.TotalFloat, why = s.Why
        };
        var steps = Core.CriticalPath.Steps(g);
        return new { steps = steps.Select(Step), near = Core.CriticalPath.Near(g).Select(Step), days = Core.CriticalPath.Days(g, steps), finish = g.Project.ExpectedFinish.Pl() };
    }

    [HttpPost]
    public async Task<IActionResult> Edit(Guid id, [FromBody] EditRequest r)
    {
        EnsureValid();
        await items.UpdateScheduleAsync(r.Id, new ScheduleChange(r.Title, r.Duration, r.Start, r.ClearConstraint, r.Percent, r.Hours, r.Predecessors, Finish: r.Finish));
        return Json(new { ok = true });
    }

    [HttpPost]
    public async Task<IActionResult> Add(Guid id, Guid phaseId, WorkItemType type, string title, Guid? parentId)
    {
        EnsureValid();
        var item = await items.CreateAsync(phaseId, type, title, parentId);
        return Json(new { id = item.Id, message = $"Dodano #{item.Number}." });
    }

    [HttpPost] public async Task<IActionResult> Remove(Guid id, Guid itemId) { await items.DeleteAsync(itemId); return Json(new { message = "Usunięto zadanie." }); }
    [HttpPost] public async Task<IActionResult> Indent(Guid id, Guid itemId, bool deeper) { await items.IndentAsync(itemId, deeper); return Json(new { ok = true }); }
    [HttpPost] public async Task<IActionResult> Reorder(Guid id, Guid itemId, int direction) { await items.ReorderAsync(itemId, direction); return Json(new { ok = true }); }
    [HttpPost] public async Task<IActionResult> Link(Guid id, [FromBody] LinkRequest r) { EnsureValid(); await planning.AddDependencyAsync(id, r.From, r.To, r.Type, 0); return Json(new { ok = true }); }
    [HttpPost] public async Task<IActionResult> Unlink(Guid id, Guid linkId) { await planning.RemoveDependencyAsync(id, linkId); return Json(new { message = "Usunięto zależność." }); }
    [HttpPost] public async Task<IActionResult> Baseline(Guid id, string? name) { await planning.SaveBaselineAsync(id, name); return Json(new { message = "Zapisano plan bazowy." }); }
}
