using HybridPM.Core;
using HybridPM.Web.Infrastructure;
using HybridPM.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HybridPM.Web.Controllers;

/// <summary>Tablica wzorowana na Trello. W fazie zwinnej pokazuje trwający sprint, w kaskadowej zadania harmonogramu.</summary>
public class BoardController(AppDbContext db, AccessService access, WorkItemService items) : ProjectController(db, access)
{
    public async Task<IActionResult> Index(Guid id, Guid? phaseId, string? q, Guid? userId)
    {
        var (g, _) = await OpenAsync(id, "board");
        var phase = g.Phases.FirstOrDefault(p => p.Id == phaseId) ?? g.Phases.FirstOrDefault(p => p.Status == PhaseStatus.Active) ?? g.Phases.FirstOrDefault();
        var sprint = phase?.Sprints.FirstOrDefault(s => s.Status == SprintStatus.Active);
        var cards = new List<WorkItem>();
        if (phase is not null)
        {
            var ids = (phase.Mode == PhaseMode.Agile ? g.Backlog(phase.Id).Where(i => sprint is not null && i.SprintId == sprint.Id) : g.Leaves(phase.Id)).Select(i => i.Id).ToList();
            // Osobne wczytanie powiązań potrzebnych na kartach.
            cards = await Db.WorkItems.AsNoTracking().Include(w => w.Assignments).ThenInclude(a => a.User).Include(w => w.Labels).ThenInclude(l => l.Label)
                .Include(w => w.Checklist).Include(w => w.Comments).Where(w => ids.Contains(w.Id)).ToListAsync();
            if (!string.IsNullOrWhiteSpace(q))
                cards = [.. cards.Where(c => c.Title.Contains(q.Trim(), StringComparison.CurrentCultureIgnoreCase) || $"#{c.Number}" == q.Trim() || c.Number.ToString() == q.Trim()
                    || c.Labels.Any(l => l.Label.Name.Contains(q.Trim(), StringComparison.CurrentCultureIgnoreCase)))];
            if (userId is not null) cards = [.. cards.Where(c => c.Assignments.Any(a => a.UserId == userId))];
        }
        var members = await Db.Members.Include(m => m.User).Where(m => m.ProjectId == id).ToListAsync();
        return View(new BoardPage(g, phase, sprint, [.. cards.OrderBy(c => c.BoardPosition)],
            g.Items.Where(i => i.Type == WorkItemType.Epic).ToDictionary(i => i.Id, i => i.Title), q, userId, members));
    }

    [HttpPost]
    public async Task<IActionResult> Move(Guid id, Guid itemId, Guid columnId, int index, int version)
    {
        EnsureValid();
        var before = await FinishAsync(id);
        await items.MoveAsync(itemId, columnId, index, version);
        var after = await FinishAsync(id);
        return Json(new { message = before != after ? $"Termin projektu zmienił się z {before.Pl()} na {after.Pl()}." : null });
    }

    /// <summary>Szybkie dodanie karty samym tytułem.</summary>
    [HttpPost]
    public async Task<IActionResult> QuickAdd(Guid id, Guid phaseId, Guid columnId, Guid? sprintId, string title)
    {
        EnsureValid();
        await items.CreateAsync(phaseId, sprintId is null ? WorkItemType.Task : WorkItemType.Story, title, null, columnId, sprintId);
        return Json(new { message = "Dodano kartę." });
    }

    [HttpPost]
    public async Task<IActionResult> SaveColumn(Guid id, Guid? columnId, string name, ColumnCategory category, int? wipLimit)
    {
        EnsureValid();
        await items.SaveColumnAsync(id, columnId, name, category, wipLimit);
        return Done("Zapisano kolumnę.", nameof(Index), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> DeleteColumn(Guid id, Guid columnId)
    {
        await items.DeleteColumnAsync(id, columnId);
        return Done("Usunięto kolumnę.", nameof(Index), new { id });
    }

    private async Task<DateOnly?> FinishAsync(Guid id) => (await Db.Projects.AsNoTracking().Where(p => p.Id == id).Select(p => new { p.ExpectedFinish }).FirstOrDefaultAsync())?.ExpectedFinish;
}
