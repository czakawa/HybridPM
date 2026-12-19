using HybridPM.Planning;
using Microsoft.EntityFrameworkCore;

namespace HybridPM.Core;

public sealed record SprintBar(string Name, DateOnly Start, DateOnly Finish, string State);

/// <summary>Prognoza fazy zwinnej do pokazania użytkownikowi.</summary>
public sealed record PhaseForecast(Phase Phase, AgileForecast Forecast, int RemainingPoints, int TotalPoints, int Unestimated, string? Warning);

/// <summary>
/// Łączy dane projektu z silnikiem planowania. Wołany po każdej zmianie, która wpływa na terminy,
/// w tej samej transakcji, więc tablica i Gantt pokazują zawsze ten sam stan.
/// </summary>
public class PlanningService(AppDbContext db, AccessService access, AuditLog audit, NotificationService notifications)
{
    // ---------- Przeliczanie ----------

    /// <summary>Zapisuje oczekujące zmiany, przelicza projekt i zapisuje wynik.</summary>
    public async Task<ProjectGraph> RecalculateAsync(Guid projectId)
    {
        await db.SaveChangesAsync();
        var graph = await ProjectGraph.LoadAsync(db, projectId);
        var before = graph.Project.ExpectedFinish;
        Recalculate(graph);
        if (before is not null && graph.Project.Status == ProjectStatus.Active && graph.Project.ExpectedFinish != before)
            await notifications.ScheduleChangedAsync(graph.Project);
        await db.SaveChangesAsync();
        return graph;
    }

    public static void Recalculate(ProjectGraph g)
    {
        NetworkSchedule expected;
        try { expected = Solve(g, Variant.Expected); }
        catch (CycleException e)
        {
            var names = g.Items.Where(i => e.Tasks.Contains(i.Id)).Select(i => $"#{i.Number}");
            throw new DomainException($"Ta zależność tworzy cykl między zadaniami: {string.Join(", ", names)}.");
        }

        foreach (var item in g.Items.Where(g.IsNode))
        {
            var t = expected.Tasks[item.Id];
            var duration = t.EarlyFinish - t.EarlyStart;
            if (item.Type == WorkItemType.AgileBlock) item.DurationDays = duration;
            item.PlannedFinish = t.EarlyFinish > 0 ? g.Calendar.ToDate(t.EarlyFinish - 1) : g.Calendar.Origin;
            item.PlannedStart = duration > 0 ? g.Calendar.ToDate(t.EarlyStart) : item.PlannedFinish;
            item.TotalFloat = t.TotalFloat;
            item.IsCritical = t.IsCritical;
        }
        foreach (var root in g.Items.Where(i => i.ParentId is null && g.IsSummary(i))) RollUp(g, root);

        g.Project.ExpectedFinish = Finish(g, expected);
        g.Project.OptimisticFinish = Finish(g, Solve(g, Variant.Optimistic));
        g.Project.PessimisticFinish = Finish(g, Solve(g, Variant.Pessimistic));
    }

    private static DateOnly? Finish(ProjectGraph g, NetworkSchedule s) =>
        s.Tasks.Count == 0 ? null : g.Calendar.ToDate(Math.Max(0, s.ProjectFinish - 1));

    private static NetworkSchedule Solve(ProjectGraph g, Variant variant)
    {
        // Praca niewykonana w trwającym projekcie nie może wypaść w przeszłości.
        var status = g.Project.Status == ProjectStatus.Active ? g.Calendar.StartOffset(g.Project.Today) : 0;
        var nodes = g.Items.Where(g.IsNode).ToList();
        var ids = nodes.Select(n => n.Id).ToHashSet();
        var tasks = nodes.Select(n => n.Type == WorkItemType.AgileBlock ? AgileNode(g, n, variant, status) : WaterfallNode(g, n, status)).ToList();
        var links = g.Links.Where(l => ids.Contains(l.PredecessorId) && ids.Contains(l.SuccessorId))
            .Select(l => new NetworkLink(l.PredecessorId, l.SuccessorId, l.Type, l.LagDays)).ToList();
        return CpmScheduler.Calculate(tasks, links);
    }

    private static NetworkTask WaterfallNode(ProjectGraph g, WorkItem item, int status)
    {
        var c = g.Calendar;
        var milestone = item.Type == WorkItemType.Milestone;
        var duration = milestone ? 0 : Math.Max(1, item.DurationDays);

        if (item.ActualFinish is { } finished)
        {
            var end = c.FinishOffset(finished);
            var begin = milestone ? end : Math.Min(end, c.StartOffset(item.ActualStart ?? finished));
            return new NetworkTask(item.Id, end - begin, ActualStart: begin, ActualFinish: end);
        }
        if (item.ActualStart is { } started && !milestone)
        {
            var begin = c.StartOffset(started);
            var remaining = (int)Math.Ceiling(duration * (100 - item.PercentComplete) / 100d - 1e-9);
            var end = Math.Max(begin, status) + remaining;
            return new NetworkTask(item.Id, Math.Max(1, end - begin), ActualStart: begin);
        }
        var notBefore = item.ConstraintDate is { } date ? (milestone ? c.FinishOffset(date) : c.StartOffset(date)) : 0;
        return new NetworkTask(item.Id, duration, Math.Max(notBefore, status));
    }

    /// <summary>Czas bloku zwinnego: zamknięte sprinty plus prognoza pozostałych.</summary>
    private static NetworkTask AgileNode(ProjectGraph g, WorkItem block, Variant variant, int status)
    {
        var c = g.Calendar;
        var phase = g.Phases.First(p => p.Id == block.PhaseId);
        var info = Forecast(g, phase);
        var sprints = info.Forecast.Sprints(variant);
        var started = phase.Sprints.Where(s => s.Status != SprintStatus.Planned).OrderBy(s => s.Number).ToList();

        // Bez oszacowanego backlogu albo przy zerowej prędkości zostaje ostatni znany czas.
        if (started.Count == 0)
            return new NetworkTask(block.Id, info.TotalPoints == 0 || sprints is null or 0
                ? Math.Max(1, block.DurationDays) : sprints.Value * phase.SprintLengthDays, status);

        var begin = c.StartOffset(started[0].StartDate);
        var lastClosed = started.LastOrDefault(s => s.Status == SprintStatus.Closed);
        var active = started.FirstOrDefault(s => s.Status == SprintStatus.Active);
        if (phase.Status == PhaseStatus.Completed)
        {
            var done = c.FinishOffset((lastClosed ?? started[^1]).EndDate);
            return new NetworkTask(block.Id, done - begin, ActualStart: begin, ActualFinish: done);
        }

        int end;
        if (sprints is null) end = begin + Math.Max(1, block.DurationDays);
        else if (active is not null) end = c.StartOffset(active.StartDate) + Math.Max(1, sprints.Value) * phase.SprintLengthDays;
        else if (sprints == 0) end = c.FinishOffset(lastClosed!.EndDate);
        else end = Math.Max(c.FinishOffset(lastClosed!.EndDate), status) + sprints.Value * phase.SprintLengthDays;
        return new NetworkTask(block.Id, Math.Max(1, end - begin), ActualStart: begin);
    }

    public static PhaseForecast Forecast(ProjectGraph g, Phase phase)
    {
        var backlog = g.Backlog(phase.Id).ToList();
        var active = phase.Sprints.FirstOrDefault(s => s.Status == SprintStatus.Active);
        // Liczba sprintów liczy się od początku trwającego sprintu, więc jego wykonane punkty też wchodzą do zakresu.
        var remaining = backlog.Where(i => !g.IsDone(i) || (active is not null && i.SprintId == active.Id)).Sum(i => i.StoryPoints ?? 0);
        var closed = phase.Sprints.Where(s => s.Status == SprintStatus.Closed).OrderBy(s => s.Number).Select(s => s.CompletedPoints).ToList();
        var forecast = AgileForecaster.Forecast(new AgilePhaseData(remaining, closed, phase.InitialVelocity, phase.VelocityWindow, phase.SprintLengthDays));
        var unestimated = backlog.Count(i => i.StoryPoints is null && !g.IsDone(i));
        var total = backlog.Sum(i => i.StoryPoints ?? 0);
        var warning = total == 0 ? "Backlog nie ma oszacowań, więc czas fazy nie wynika jeszcze z prognozy."
            : forecast.ExpectedSprints is null ? "Prędkość zespołu wynosi 0, dlatego nie można podać prognozy. Termin pozostaje bez zmian."
            : unestimated > 0 ? $"Elementy bez punktów nie wchodzą do prognozy: {unestimated}." : null;
        return new PhaseForecast(phase, forecast, backlog.Where(i => !g.IsDone(i)).Sum(i => i.StoryPoints ?? 0), total, unestimated, warning);
    }

    /// <summary>Sprinty wykonane, trwające i przewidywane, do pokazania wewnątrz bloku zwinnego.</summary>
    public static List<SprintBar> SprintBars(ProjectGraph g, Phase phase)
    {
        var bars = phase.Sprints.Where(s => s.Status != SprintStatus.Planned).OrderBy(s => s.Number)
            .Select(s => new SprintBar($"Sprint {s.Number}", s.StartDate, s.EndDate, s.Status == SprintStatus.Closed ? "closed" : "active")).ToList();
        var block = g.Block(phase.Id);
        if (block?.PlannedStart is null || phase.Status == PhaseStatus.Completed || bars.Count > 60) return bars;

        var number = phase.Sprints.Where(s => s.Status != SprintStatus.Planned).Select(s => s.Number).DefaultIfEmpty(0).Max();
        var status = g.Project.Status == ProjectStatus.Active ? g.Project.Today : DateOnly.MinValue;
        var next = bars.Count == 0 ? block.PlannedStart.Value : g.Calendar.NextWorkday(bars[^1].Finish.AddDays(1));
        if (next < status) next = g.Calendar.NextWorkday(status);
        while (next <= block.PlannedFinish && bars.Count < 60)
        {
            var end = g.Calendar.EndOfPeriod(next, phase.SprintLengthDays);
            if (end > block.PlannedFinish) end = block.PlannedFinish!.Value;
            bars.Add(new SprintBar($"Sprint {++number} (prognoza)", next, end, "forecast"));
            next = g.Calendar.NextWorkday(end.AddDays(1));
        }
        return bars;
    }

    private static void RollUp(ProjectGraph g, WorkItem summary)
    {
        var children = g.Children[summary.Id].ToList();
        foreach (var child in children.Where(g.IsSummary)) RollUp(g, child);
        summary.PlannedStart = children.Min(c => c.PlannedStart);
        summary.PlannedFinish = children.Max(c => c.PlannedFinish);
        summary.IsCritical = children.Any(c => c.IsCritical);
        summary.TotalFloat = children.Min(c => c.TotalFloat);
        summary.EstimateHours = children.Sum(c => c.EstimateHours);
        summary.PercentComplete = (int)Math.Round(100 * ProgressCalculator.Waterfall(
            children.Where(c => c.Type == WorkItemType.Task).Select(c => (c.EstimateHours, c.PercentComplete))));
        if (g.Calendar is { } cal && summary.PlannedStart is { } s && summary.PlannedFinish is { } f)
            summary.DurationDays = cal.CountWorkdays(s, f);
    }

    // ---------- Zależności ----------

    public async Task SetPredecessorsAsync(ProjectGraph g, WorkItem item, string? text)
    {
        var wanted = PredecessorParser.Parse(text);
        var numbers = g.Items.ToDictionary(i => i.Number);
        foreach (var old in g.Links.Where(l => l.SuccessorId == item.Id).ToList())
        {
            g.Links.Remove(old);
            db.Dependencies.Remove(old);
        }
        // Usunięcie musi trafić do bazy przed dodaniem, bo para zadań jest unikalna.
        await db.SaveChangesAsync();
        foreach (var p in wanted)
        {
            if (!numbers.TryGetValue(p.Number, out var predecessor)) throw new DomainException($"Nie ma zadania o numerze {p.Number}.");
            AddLink(g, predecessor, item, p.Type, p.Lag);
        }
    }

    public async Task AddDependencyAsync(Guid projectId, Guid predecessorId, Guid successorId, DependencyType type, int lag)
    {
        await access.RequireEditableAsync(projectId, AccessService.Managers);
        await using var tx = await db.Database.BeginTransactionAsync();
        var g = await ProjectGraph.LoadAsync(db, projectId);
        var from = g.Items.FirstOrDefault(i => i.Id == predecessorId) ?? throw new NotFoundException();
        var to = g.Items.FirstOrDefault(i => i.Id == successorId) ?? throw new NotFoundException();
        AddLink(g, from, to, type, lag);
        audit.Add(projectId, to.Id, $"Dodano zależność {PredecessorParser.Format(from.Number, type, lag)} do zadania #{to.Number}");
        await RecalculateAsync(projectId);
        await tx.CommitAsync();
    }

    public async Task RemoveDependencyAsync(Guid projectId, Guid dependencyId)
    {
        await access.RequireEditableAsync(projectId, AccessService.Managers);
        await using var tx = await db.Database.BeginTransactionAsync();
        var link = await db.Dependencies.FirstOrDefaultAsync(d => d.Id == dependencyId && d.ProjectId == projectId) ?? throw new NotFoundException();
        db.Dependencies.Remove(link);
        audit.Add(projectId, link.SuccessorId, "Usunięto zależność");
        await RecalculateAsync(projectId);
        await tx.CommitAsync();
    }

    private void AddLink(ProjectGraph g, WorkItem from, WorkItem to, DependencyType type, int lag)
    {
        if (from.Id == to.Id) throw new DomainException("Zadanie nie może zależeć od samego siebie.");
        if (!g.IsNode(from) || !g.IsNode(to))
            throw new DomainException("Zależności łączą zadania, kamienie milowe i bloki zwinne. Zadanie zbiorcze połącz przez jego podzadania.");
        if (g.Links.Any(l => l.PredecessorId == from.Id && l.SuccessorId == to.Id))
            throw new DomainException($"Zadania #{from.Number} i #{to.Number} są już połączone.");
        var link = new Dependency { ProjectId = g.Project.Id, PredecessorId = from.Id, SuccessorId = to.Id, Type = Limits.Defined(type), LagDays = Math.Clamp(lag, -365, 365) };
        g.Links.Add(link);
        db.Dependencies.Add(link);
    }

    // ---------- Plan bazowy ----------

    public async Task SaveBaselineAsync(Guid projectId, string? name)
    {
        await access.RequireEditableAsync(projectId, AccessService.Managers);
        await using var tx = await db.Database.BeginTransactionAsync();
        var g = await RecalculateAsync(projectId);
        if (g.Project.ExpectedFinish is null) throw new DomainException("Harmonogram jest pusty, nie ma czego zapisać.");
        var baseline = new Baseline
        {
            ProjectId = projectId, ProjectFinish = g.Project.ExpectedFinish,
            Name = string.IsNullOrWhiteSpace(name) ? $"Plan z {g.Project.Today:dd.MM.yyyy}" : name.Trim()
        };
        db.Baselines.Add(baseline);
        foreach (var i in g.Items.Where(i => (i.IsWaterfall || i.Type == WorkItemType.AgileBlock) && i.PlannedStart is not null))
            db.BaselineItems.Add(new BaselineItem { BaselineId = baseline.Id, WorkItemId = i.Id, StartDate = i.PlannedStart!.Value, FinishDate = i.PlannedFinish!.Value });
        audit.Add(projectId, null, $"Zapisano plan bazowy „{baseline.Name}”, koniec {baseline.ProjectFinish:dd.MM.yyyy}");
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    public async Task<Baseline?> LatestBaselineAsync(Guid projectId) =>
        await db.Baselines.AsNoTracking().Include(b => b.Items).Where(b => b.ProjectId == projectId).OrderByDescending(b => b.CreatedAt).FirstOrDefaultAsync();
}
