namespace HybridPM.Core;

/// <summary>Krok ścieżki krytycznej z wyjaśnieniem, dlaczego nie ma zapasu.</summary>
public sealed record CriticalStep(WorkItem Item, Phase Phase, string Why);

/// <summary>Kroki ścieżki krytycznej w kolejności wykonania; wspólne dla Gantta i raportu.</summary>
public static class CriticalPath
{
    public static List<CriticalStep> Steps(ProjectGraph g) =>
        [.. g.Items.Where(i => g.IsNode(i) && i.IsCritical && i.PlannedStart is not null)
            .OrderBy(i => i.PlannedStart).ThenBy(i => i.PlannedFinish).ThenBy(i => i.Number).Select(i => Step(g, i))];

    /// <summary>Kroki niezakończone z zapasem 1–3 dni roboczych.</summary>
    public static List<CriticalStep> Near(ProjectGraph g) =>
        [.. g.Items.Where(i => g.IsNode(i) && !i.IsCritical && i.ActualFinish is null && i.TotalFloat is >= 1 and <= 3)
            .OrderBy(i => i.TotalFloat).ThenBy(i => i.PlannedStart).Take(10).Select(i => Step(g, i))];

    /// <summary>Dni robocze od początku pierwszego kroku krytycznego do oczekiwanego końca projektu.</summary>
    public static int Days(ProjectGraph g, List<CriticalStep> steps) =>
        steps.FirstOrDefault()?.Item.PlannedStart is { } f && g.Project.ExpectedFinish is { } e && e >= f ? g.Calendar.CountWorkdays(f, e) : 0;

    private static CriticalStep Step(ProjectGraph g, WorkItem i) => new(i, g.Phases.First(p => p.Id == i.PhaseId), Why(g, i));

    private static string Why(ProjectGraph g, WorkItem i)
    {
        var byId = g.Items.ToDictionary(x => x.Id);
        var incoming = g.Links.Where(l => l.SuccessorId == i.Id && byId.ContainsKey(l.PredecessorId)).ToList();
        var drivers = incoming.Where(l => byId[l.PredecessorId].IsCritical && g.IsNode(byId[l.PredecessorId]))
            .Select(l => $"po #{byId[l.PredecessorId].Number} {byId[l.PredecessorId].Title} ({l.Type}{(l.LagDays == 0 ? "" : l.LagDays.ToString("+0;-0"))})").ToList();
        var before = incoming.Select(l => byId[l.PredecessorId]).ToList();
        var reasons = new List<string>();
        if (drivers.Count > 0) reasons.Add(string.Join("; ", drivers));
        else if (before.Count > 0 && before.All(b => b.ActualFinish is not null || g.IsDone(b)))
            reasons.Add($"poprzednicy zakończeni ({string.Join(", ", before.Select(b => $"#{b.Number}"))})");
        else if (i.ActualStart is not null) reasons.Add($"już trwa (od {i.ActualStart:dd.MM.yyyy})");
        else if (i.ConstraintDate is not null) reasons.Add($"nie może zacząć się wcześniej niż {i.ConstraintDate:dd.MM.yyyy}");
        else reasons.Add("rozpoczyna ścieżkę");
        if (i.Type == WorkItemType.AgileBlock) reasons.Add("czas fazy zwinnej wynika z prognozy prędkości");
        return string.Join(", ", reasons);
    }
}
