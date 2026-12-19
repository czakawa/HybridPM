using Microsoft.EntityFrameworkCore;

namespace HybridPM.Core;

public sealed record SprintCloseResult(int Number, int Completed, int Returned, DateOnly? FinishBefore, DateOnly? FinishAfter, string? Warning);
public sealed record BurndownPoint(DateOnly Day, double Ideal, int? Remaining);

public class SprintService(AppDbContext db, AccessService access, PlanningService planning, AuditLog audit)
{
    public async Task<Guid> CreateAsync(Guid phaseId, string? goal, DateOnly? start)
    {
        var phase = await FindPhaseAsync(phaseId);
        Limits.Date(start);
        var g = await ProjectGraph.LoadAsync(db, phase.ProjectId);
        if (phase.Sprints.Any(s => s.Status == SprintStatus.Planned)) throw new DomainException("Jest już zaplanowany sprint. Rozpocznij go albo usuń.");
        var last = phase.Sprints.OrderByDescending(s => s.Number).FirstOrDefault();
        var from = g.Calendar.NextWorkday(start ?? last?.EndDate.AddDays(1) ?? g.Block(phaseId)?.PlannedStart ?? g.Project.Today);
        if (last is not null && from <= last.EndDate) throw new DomainException($"Sprint musi zacząć się po {last.EndDate:dd.MM.yyyy}, czyli po końcu poprzedniego.");
        if (from < g.Project.StartDate) throw new DomainException("Sprint nie może zacząć się przed początkiem projektu.");
        var sprint = new Sprint
        {
            PhaseId = phaseId, Number = (last?.Number ?? 0) + 1, Goal = goal?.Trim(),
            StartDate = from, EndDate = g.Calendar.EndOfPeriod(from, phase.SprintLengthDays)
        };
        db.Sprints.Add(sprint);
        audit.Add(phase.ProjectId, sprint.Id, $"Zaplanowano sprint {sprint.Number}");
        await db.SaveChangesAsync();
        return sprint.Id;
    }

    public async Task DeleteAsync(Guid sprintId)
    {
        var (sprint, phase) = await FindSprintAsync(sprintId);
        if (sprint.Status != SprintStatus.Planned) throw new DomainException("Można usunąć tylko sprint, który się nie rozpoczął.");
        foreach (var item in await db.WorkItems.Where(w => w.SprintId == sprintId).ToListAsync()) item.SprintId = null;
        db.Sprints.Remove(sprint);
        audit.Add(phase.ProjectId, sprintId, $"Usunięto sprint {sprint.Number}");
        await db.SaveChangesAsync();
    }

    /// <summary>Ustala kolejność backlogu i przynależność do sprintu po przeciągnięciu elementu.</summary>
    public async Task ArrangeAsync(Guid phaseId, Guid itemId, Guid? sprintId, int index)
    {
        var phase = await FindPhaseAsync(phaseId);
        await using var tx = await db.Database.BeginTransactionAsync();
        var g = await ProjectGraph.LoadAsync(db, phase.ProjectId);
        var item = g.Backlog(phaseId).FirstOrDefault(i => i.Id == itemId) ?? throw new NotFoundException();
        if (g.IsDone(item)) throw new DomainException("Wykonanego elementu nie można przenieść.");
        if (item.SprintId != sprintId)
        {
            if (sprintId is { } sid && phase.Sprints.FirstOrDefault(s => s.Id == sid) is not { Status: not SprintStatus.Closed })
                throw new DomainException("Do zamkniętego sprintu nie można nic dodać.");
            item.SprintId = sprintId;
            // Element wyjęty ze sprintu wraca do stanu początkowego.
            if (sprintId is null) ResetToTodo(g, item);
            item.Version++;
            audit.Add(phase.ProjectId, itemId, sprintId is null ? $"#{item.Number} wraca do backlogu" : $"#{item.Number} trafia do sprintu");
        }
        var list = g.Backlog(phaseId).Where(i => i.SprintId == sprintId && i.Id != itemId && !g.IsDone(i)).OrderBy(i => i.Position).ToList();
        list.Insert(Math.Clamp(index, 0, list.Count), item);
        // Sprint wyprzedza backlog, więc jego elementy dostają niższe numery kolejności.
        var ordered = g.Backlog(phaseId).Where(i => !list.Contains(i)).OrderBy(i => i.Position).ToList();
        var all = sprintId is null ? ordered.Concat(list) : list.Concat(ordered);
        var position = 1;
        foreach (var i in all.ToList()) i.Position = position++;
        await planning.RecalculateAsync(phase.ProjectId);
        await tx.CommitAsync();
    }

    public async Task StartAsync(Guid sprintId)
    {
        var (sprint, phase) = await FindSprintAsync(sprintId);
        if (phase.Status != PhaseStatus.Active) throw new DomainException($"Faza „{phase.Name}” nie trwa. Rozpocznij ją na stronie projektu.");
        if (sprint.Status != SprintStatus.Planned) throw new DomainException("Ten sprint już się rozpoczął.");
        if (phase.Sprints.Any(s => s.Status == SprintStatus.Active)) throw new DomainException("W fazie trwa już inny sprint. Najpierw go zamknij.");
        var items = await db.WorkItems.Where(w => w.SprintId == sprintId).ToListAsync();
        if (items.Count == 0) throw new DomainException("Sprint jest pusty. Przeciągnij do niego elementy backlogu.");
        if (items.Any(i => i.StoryPoints is null)) throw new DomainException("Wszystkie elementy sprintu muszą mieć punkty.");
        await using var tx = await db.Database.BeginTransactionAsync();
        sprint.Status = SprintStatus.Active;
        sprint.CommittedPoints = items.Sum(i => i.StoryPoints ?? 0);
        audit.Add(phase.ProjectId, sprintId, $"Rozpoczęto sprint {sprint.Number}: {sprint.CommittedPoints} pkt");
        await planning.RecalculateAsync(phase.ProjectId);
        await tx.CommitAsync();
    }

    /// <summary>
    /// Kluczowy punkt modelu hybrydowego: wykonane punkty zmieniają prędkość,
    /// prędkość zmienia czas fazy zwinnej, a ten przesuwa dalsze zadania kaskadowe.
    /// </summary>
    public async Task<SprintCloseResult> CloseAsync(Guid sprintId)
    {
        var (sprint, phase) = await FindSprintAsync(sprintId);
        if (sprint.Status != SprintStatus.Active) throw new ConflictException("Ten sprint nie jest już otwarty.");
        await using var tx = await db.Database.BeginTransactionAsync();
        var g = await ProjectGraph.LoadAsync(db, phase.ProjectId);
        var before = g.Project.ExpectedFinish;
        var items = g.Backlog(phase.Id).Where(i => i.SprintId == sprintId).ToList();
        var open = items.Where(i => !g.IsDone(i)).ToList();
        sprint.CompletedPoints = items.Where(g.IsDone).Sum(i => i.StoryPoints ?? 0);
        sprint.Status = SprintStatus.Closed;
        foreach (var item in open)
        {
            item.SprintId = null;
            ResetToTodo(g, item);
            item.Version++;
        }
        audit.Add(phase.ProjectId, sprintId, $"Zamknięto sprint {sprint.Number}: wykonano {sprint.CompletedPoints} z {sprint.CommittedPoints} pkt");
        var after = await planning.RecalculateAsync(phase.ProjectId);
        if (after.Project.ExpectedFinish != before)
            audit.Add(phase.ProjectId, null, $"Termin projektu zmienił się z {before:dd.MM.yyyy} na {after.Project.ExpectedFinish:dd.MM.yyyy}");
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        var warning = PlanningService.Forecast(after, after.Phases.First(p => p.Id == phase.Id)).Warning;
        return new SprintCloseResult(sprint.Number, sprint.CompletedPoints, open.Count, before, after.Project.ExpectedFinish, warning);
    }

    /// <summary>Wykres spalania: punkty pozostałe na koniec każdego dnia roboczego sprintu.</summary>
    public static List<BurndownPoint> Burndown(ProjectGraph g, Sprint sprint)
    {
        var items = g.Backlog(sprint.PhaseId).Where(i => i.SprintId == sprint.Id).ToList();
        var total = Math.Max(sprint.CommittedPoints, items.Sum(i => i.StoryPoints ?? 0));
        var days = new List<DateOnly>();
        for (var d = sprint.StartDate; d <= sprint.EndDate; d = d.AddDays(1)) if (g.Calendar.IsWorkday(d)) days.Add(d);
        var points = new List<BurndownPoint> { new(sprint.StartDate, total, total) };
        for (var i = 0; i < days.Count; i++)
        {
            int? remaining = days[i] > g.Project.Today && sprint.Status != SprintStatus.Closed ? null
                : total - items.Where(x => g.IsDone(x) && x.ActualFinish <= days[i]).Sum(x => x.StoryPoints ?? 0);
            points.Add(new(days[i], Math.Round(total * (1 - (i + 1d) / days.Count), 1), remaining));
        }
        return points;
    }

    private static void ResetToTodo(ProjectGraph g, WorkItem item)
    {
        item.ColumnId = g.Columns.First(c => c.Category == ColumnCategory.Todo).Id;
        item.ActualStart = item.ActualFinish = null;
        item.PercentComplete = 0;
    }

    private async Task<Phase> FindPhaseAsync(Guid id)
    {
        var phase = await db.Phases.Include(p => p.Sprints).FirstOrDefaultAsync(p => p.Id == id) ?? throw new NotFoundException("Nie znaleziono fazy.");
        await access.RequireEditableAsync(phase.ProjectId, AccessService.BacklogOwners);
        if (phase.Mode != PhaseMode.Agile) throw new DomainException("Sprinty dotyczą tylko faz zwinnych.");
        return phase;
    }

    private async Task<(Sprint, Phase)> FindSprintAsync(Guid id)
    {
        var sprint = await db.Sprints.FirstOrDefaultAsync(s => s.Id == id) ?? throw new NotFoundException("Nie znaleziono sprintu.");
        return (sprint, await FindPhaseAsync(sprint.PhaseId));
    }
}
