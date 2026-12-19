using HybridPM.Planning;
using Microsoft.EntityFrameworkCore;

namespace HybridPM.Core;

/// <summary>Pełny stan projektu wczytany do pamięci na potrzeby obliczeń i widoków.</summary>
public class ProjectGraph
{
    public required Project Project { get; init; }
    public required List<Phase> Phases { get; init; }
    public required List<WorkItem> Items { get; init; }
    public required List<Dependency> Links { get; init; }
    public required List<BoardColumn> Columns { get; init; }
    public required WorkCalendar Calendar { get; init; }

    private ILookup<Guid, WorkItem>? _children;
    private Dictionary<Guid, ColumnCategory>? _categories;

    public static async Task<ProjectGraph> LoadAsync(AppDbContext db, Guid projectId)
    {
        var project = await db.Projects.FirstOrDefaultAsync(p => p.Id == projectId) ?? throw new NotFoundException("Nie znaleziono projektu.");
        var phases = await db.Phases.Include(p => p.Sprints).Include(p => p.Gate).Where(p => p.ProjectId == projectId).OrderBy(p => p.Position).ToListAsync();
        var items = await db.WorkItems.Where(w => w.ProjectId == projectId).OrderBy(w => w.Position).ToListAsync();
        var links = await db.Dependencies.Where(d => d.ProjectId == projectId).ToListAsync();
        var columns = await db.Columns.Where(c => c.ProjectId == projectId).OrderBy(c => c.Position).ToListAsync();
        var daysOff = await db.DaysOff.Select(d => d.Day).ToListAsync();
        return new ProjectGraph
        {
            Project = project, Phases = phases, Items = items, Links = links, Columns = columns,
            Calendar = new WorkCalendar(project.StartDate, daysOff)
        };
    }

    public ILookup<Guid, WorkItem> Children => _children ??= Items.Where(i => i.ParentId is not null).ToLookup(i => i.ParentId!.Value);
    public bool HasChildren(WorkItem item) => Children[item.Id].Any();
    /// <summary>Zadanie zbiorcze: kaskadowe z podzadaniami; daty i postęp wynikają z podzadań.</summary>
    public bool IsSummary(WorkItem item) => item.IsWaterfall && HasChildren(item);
    /// <summary>Elementy, które są węzłami sieci zależności.</summary>
    public bool IsNode(WorkItem item) => item.Type == WorkItemType.AgileBlock || (item.IsWaterfall && !HasChildren(item));

    public bool IsDone(WorkItem item)
    {
        _categories ??= Columns.ToDictionary(c => c.Id, c => c.Category);
        return _categories.TryGetValue(item.ColumnId, out var category) && category == ColumnCategory.Done;
    }

    public IEnumerable<WorkItem> Backlog(Guid phaseId) => Items.Where(i => i.PhaseId == phaseId && i.IsBacklogItem);
    public IEnumerable<WorkItem> Leaves(Guid phaseId) => Items.Where(i => i.PhaseId == phaseId && i.IsWaterfall && !HasChildren(i));
    public WorkItem? Block(Guid phaseId) => Items.FirstOrDefault(i => i.PhaseId == phaseId && i.Type == WorkItemType.AgileBlock);

    public double Progress(Phase phase)
    {
        if (phase.Mode == PhaseMode.Agile)
        {
            var backlog = Backlog(phase.Id).ToList();
            return ProgressCalculator.Agile(backlog.Where(IsDone).Sum(i => i.StoryPoints ?? 0), backlog.Sum(i => i.StoryPoints ?? 0));
        }
        return ProgressCalculator.Waterfall(Leaves(phase.Id).Where(i => i.Type == WorkItemType.Task).Select(i => (i.EstimateHours, i.PercentComplete)));
    }

    public double Progress() => ProgressCalculator.Project(Phases.Select(p => (p.PlannedEffort, Progress(p))));

    public (DateOnly Start, DateOnly Finish)? Dates(Phase phase)
    {
        var dated = Items.Where(i => i.PhaseId == phase.Id && IsNode(i) && i.PlannedStart is not null && i.PlannedFinish is not null).ToList();
        return dated.Count == 0 ? null : (dated.Min(i => i.PlannedStart!.Value), dated.Max(i => i.PlannedFinish!.Value));
    }

    /// <summary>Zadania w kolejności harmonogramu wraz z numerem WBS i poziomem.</summary>
    public IEnumerable<(WorkItem Item, string Wbs, int Level)> Outline(Phase phase)
    {
        var roots = Items.Where(i => i.PhaseId == phase.Id && (i.IsWaterfall || i.Type == WorkItemType.AgileBlock) && i.ParentId is null);
        return Walk(roots, (phase.Position + 1).ToString(), 1);

        IEnumerable<(WorkItem, string, int)> Walk(IEnumerable<WorkItem> level, string prefix, int depth)
        {
            var n = 0;
            foreach (var item in level.OrderBy(i => i.Position))
            {
                var wbs = $"{prefix}.{++n}";
                yield return (item, wbs, depth);
                foreach (var child in Walk(Children[item.Id].Where(c => c.IsWaterfall), wbs, depth + 1)) yield return child;
            }
        }
    }
}
