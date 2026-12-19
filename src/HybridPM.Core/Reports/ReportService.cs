using Microsoft.EntityFrameworkCore;

namespace HybridPM.Core;

public enum Health { Good, Warning, Danger }

public sealed record ProjectSummary(Project Project, Approach Approach, double Progress, DateOnly? BaselineFinish, int DelayDays,
    Health Health, string HealthReason, int OpenItems, int OverdueItems);

public sealed record DashboardItem(WorkItem Item, string ProjectCode, string ProjectName, DateOnly Due, int DaysLeft);

public sealed record Dashboard(List<ProjectSummary> Projects, List<DashboardItem> Overdue, List<DashboardItem> Upcoming, List<DashboardItem> Mine,
    Dictionary<ColumnCategory, int> ItemsByState);

public sealed record LoadCell(double Hours, double Capacity)
{
    public int Percent => Capacity > 0 ? (int)Math.Round(100 * Hours / Capacity) : Hours > 0 ? 999 : 0;
}
public sealed record LoadRow(AppUser User, List<LoadCell> Weeks);
public sealed record Workload(List<DateOnly> Weeks, List<LoadRow> Rows);

public class ReportService(AppDbContext db, ICurrentUser user)
{
    public async Task<List<ProjectGraph>> MyProjectsAsync(bool includeArchived = false)
    {
        var ids = await db.Members.Where(m => m.UserId == user.Id).Select(m => m.ProjectId).ToListAsync();
        var projects = await db.Projects.Where(p => ids.Contains(p.Id)).OrderBy(p => p.Name).ToListAsync();
        var graphs = new List<ProjectGraph>();
        foreach (var p in projects.Where(p => includeArchived || p.Status != ProjectStatus.Archived)) graphs.Add(await ProjectGraph.LoadAsync(db, p.Id));
        return graphs;
    }

    public async Task<ProjectSummary> SummaryAsync(ProjectGraph g)
    {
        var baseline = await db.Baselines.AsNoTracking().Where(b => b.ProjectId == g.Project.Id).OrderByDescending(b => b.CreatedAt).FirstOrDefaultAsync();
        return Summarize(g, baseline?.ProjectFinish);
    }

    public static ProjectSummary Summarize(ProjectGraph g, DateOnly? baselineFinish)
    {
        var p = g.Project;
        var delay = baselineFinish is { } b && p.ExpectedFinish is { } e
            ? e > b ? g.Calendar.CountWorkdays(b.AddDays(1), e) : -g.Calendar.CountWorkdays(e.AddDays(1), b) : 0;
        var overdue = Dated(g).Count(x => x.Due < p.Today);
        var (health, reason) =
            p.Deadline is { } d && p.ExpectedFinish > d ? (Health.Danger, $"Oczekiwany koniec przekracza termin {d:dd.MM.yyyy}")
            : p.Deadline is { } d2 && p.PessimisticFinish > d2 ? (Health.Warning, $"W wariancie pesymistycznym projekt przekroczy termin {d2:dd.MM.yyyy}")
            : delay > 0 ? (Health.Warning, $"Opóźnienie wobec planu bazowego, dni robocze: {delay}")
            : overdue > 0 ? (Health.Warning, $"Elementy po terminie: {overdue}")
            : (Health.Good, "Zgodnie z planem");
        return new ProjectSummary(p, Of(g), g.Progress(), baselineFinish, delay, health, reason, Leaves(g).Count(i => !g.IsDone(i)), overdue);
    }

    private static Approach Of(ProjectGraph g) =>
        g.Phases.Count > 0 && g.Phases.All(p => p.Mode == PhaseMode.Agile) ? Approach.Agile
        : g.Phases.Any(p => p.Mode == PhaseMode.Agile) ? Approach.Hybrid : Approach.Waterfall;

    private static IEnumerable<WorkItem> Leaves(ProjectGraph g) =>
        g.Items.Where(i => i.IsBacklogItem || (i.Type == WorkItemType.Task && !g.HasChildren(i)));

    /// <summary>Niewykonane elementy z terminem: własnym, z harmonogramu albo z końca sprintu.</summary>
    public static IEnumerable<(WorkItem Item, DateOnly Due)> Dated(ProjectGraph g)
    {
        var sprintEnds = g.Phases.SelectMany(p => p.Sprints).Where(s => s.Status == SprintStatus.Active).ToDictionary(s => s.Id, s => s.EndDate);
        foreach (var i in g.Items.Where(i => i.Type is not (WorkItemType.AgileBlock or WorkItemType.Epic) && !g.HasChildren(i) && !g.IsDone(i)))
        {
            DateOnly? due = i.DueDate ?? (i.IsWaterfall ? i.PlannedFinish : i.SprintId is { } s && sprintEnds.TryGetValue(s, out var end) ? end : null);
            if (due is { } date) yield return (i, date);
        }
    }

    public async Task<Dashboard> DashboardAsync()
    {
        var graphs = await MyProjectsAsync();
        var summaries = new List<ProjectSummary>();
        foreach (var g in graphs) summaries.Add(await SummaryAsync(g));
        var active = graphs.Where(g => g.Project.Status == ProjectStatus.Active).ToList();
        var mine = (await db.Assignments.AsNoTracking().Where(a => a.UserId == user.Id).Select(a => a.WorkItemId).ToListAsync()).ToHashSet();
        var dated = active.SelectMany(g => Dated(g).Select(x => new DashboardItem(x.Item, g.Project.Code, g.Project.Name, x.Due, x.Due.DayNumber - g.Project.Today.DayNumber))).ToList();
        var states = active.SelectMany(g => Leaves(g).Select(i => g.Columns.First(c => c.Id == i.ColumnId).Category)).GroupBy(c => c).ToDictionary(x => x.Key, x => x.Count());
        return new Dashboard(summaries,
            [.. dated.Where(d => d.DaysLeft < 0).OrderBy(d => d.DaysLeft).Take(12)],
            [.. dated.Where(d => d.DaysLeft is >= 0 and <= 14).OrderBy(d => d.DaysLeft).Take(12)],
            [.. dated.Where(d => mine.Contains(d.Item.Id)).OrderBy(d => d.Due).Take(12)],
            states);
    }

    /// <summary>
    /// Obciążenie tygodniowe ze wszystkich aktywnych projektów. Godziny zadań kaskadowych rozkładają się równo
    /// na dni robocze zadania; w fazach zwinnych liczy się procent wymiaru pracy.
    /// </summary>
    public async Task<Workload> WorkloadAsync(IReadOnlyCollection<Guid> userIds, DateOnly from, int weeks)
    {
        var monday = from.AddDays(-(((int)from.DayOfWeek + 6) % 7));
        var starts = Enumerable.Range(0, weeks).Select(i => monday.AddDays(7 * i)).ToList();
        var end = monday.AddDays(7 * weeks - 1);
        var users = await db.Users.Where(u => userIds.Contains(u.Id)).OrderBy(u => u.DisplayName).ToListAsync();
        var absences = await db.Absences.Where(a => userIds.Contains(a.UserId) && a.ToDate >= monday && a.FromDate <= end).ToListAsync();
        var projects = await db.Projects.Where(p => p.Status == ProjectStatus.Active).Select(p => p.Id).ToListAsync();
        var assignments = await db.Assignments.Include(a => a.WorkItem).Where(a => userIds.Contains(a.UserId) && projects.Contains(a.WorkItem.ProjectId)).ToListAsync();
        var allocations = await db.Allocations.Include(a => a.Phase).Where(a => userIds.Contains(a.UserId) && projects.Contains(a.Phase.ProjectId)).ToListAsync();
        var phaseIds = allocations.Select(a => a.PhaseId).Distinct().ToList();
        var blocks = (await db.WorkItems.Where(w => w.Type == WorkItemType.AgileBlock && phaseIds.Contains(w.PhaseId)).ToListAsync()).ToDictionary(b => b.PhaseId);
        var daysOff = await db.DaysOff.Select(d => d.Day).ToListAsync();
        var calendar = new HybridPM.Planning.WorkCalendar(monday, daysOff);

        var rows = users.Select(u =>
        {
            var hours = new double[weeks];
            void Spread(DateOnly? s, DateOnly? f, Func<int, double> perDay)
            {
                if (s is null || f is null) return;
                var rate = perDay(Math.Max(1, calendar.CountWorkdays(s.Value, f.Value)));
                for (var w = 0; w < weeks; w++)
                {
                    var a = s.Value > starts[w] ? s.Value : starts[w];
                    var b = f.Value < starts[w].AddDays(6) ? f.Value : starts[w].AddDays(6);
                    if (a <= b) hours[w] += rate * calendar.CountWorkdays(a, b);
                }
            }
            foreach (var a in assignments.Where(a => a.UserId == u.Id && a.WorkItem.Type == WorkItemType.Task))
                Spread(a.WorkItem.PlannedStart, a.WorkItem.PlannedFinish, days => a.Hours / days);
            foreach (var a in allocations.Where(a => a.UserId == u.Id))
                if (blocks.TryGetValue(a.PhaseId, out var block)) Spread(block.PlannedStart, block.PlannedFinish, _ => u.HoursPerDay * a.Percent / 100);
            var cells = starts.Select((s, w) =>
            {
                var available = Enumerable.Range(0, 7).Select(s.AddDays).Count(d => calendar.IsWorkday(d)
                    && !absences.Any(x => x.UserId == u.Id && x.FromDate <= d && x.ToDate >= d));
                return new LoadCell(Math.Round(hours[w], 1), available * u.HoursPerDay);
            }).ToList();
            return new LoadRow(u, cells);
        }).ToList();
        return new Workload(starts, rows);
    }
}
