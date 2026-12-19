namespace HybridPM.Planning;

/// <summary>Typ zależności: koniec–początek, początek–początek, koniec–koniec, początek–koniec.</summary>
public enum DependencyType { FS, SS, FF, SF }

/// <param name="Duration">Czas trwania w dniach roboczych; 0 oznacza kamień milowy.</param>
/// <param name="NotBefore">Najwcześniejszy dozwolony początek.</param>
/// <param name="ActualStart">Rzeczywisty początek; ma pierwszeństwo przed zależnościami.</param>
/// <param name="ActualFinish">Rzeczywisty koniec; zadanie zakończone nie jest już planowane.</param>
public sealed record NetworkTask(Guid Id, int Duration, int NotBefore = 0, int? ActualStart = null, int? ActualFinish = null);

public sealed record NetworkLink(Guid From, Guid To, DependencyType Type = DependencyType.FS, int Lag = 0);

public sealed record ScheduledTask(Guid Id, int EarlyStart, int EarlyFinish, int LateStart, int LateFinish, bool IsFinished)
{
    public int TotalFloat => LateStart - EarlyStart;
    public bool IsCritical => !IsFinished && TotalFloat <= 0;
}

public sealed record NetworkSchedule(IReadOnlyDictionary<Guid, ScheduledTask> Tasks, int ProjectFinish);

/// <summary>Sieć zawiera cykl, więc nie da się ustalić kolejności zadań.</summary>
public sealed class CycleException(IReadOnlyCollection<Guid> tasks) : Exception("Zależności tworzą cykl.")
{
    public IReadOnlyCollection<Guid> Tasks { get; } = tasks;
}

/// <summary>
/// Metoda ścieżki krytycznej (CPM) z czterema typami zależności oraz opóźnieniami i wyprzedzeniami.
/// Złożoność O(V + E).
/// </summary>
public static class CpmScheduler
{
    public static NetworkSchedule Calculate(IReadOnlyCollection<NetworkTask> tasks, IReadOnlyCollection<NetworkLink> links)
    {
        var byId = tasks.ToDictionary(t => t.Id);
        var incoming = links.ToLookup(l => l.To);
        var outgoing = links.ToLookup(l => l.From);
        var order = TopologicalOrder(tasks, incoming, outgoing);

        var start = new Dictionary<Guid, int>(tasks.Count);
        var finish = new Dictionary<Guid, int>(tasks.Count);

        // Przejście w przód: najwcześniejsze terminy.
        foreach (var id in order)
        {
            var task = byId[id];
            var es = Math.Max(0, task.NotBefore);
            foreach (var link in incoming[id])
            {
                var bound = link.Type switch
                {
                    DependencyType.FS => finish[link.From] + link.Lag,
                    DependencyType.SS => start[link.From] + link.Lag,
                    DependencyType.FF => finish[link.From] + link.Lag - task.Duration,
                    _ => start[link.From] + link.Lag - task.Duration
                };
                es = Math.Max(es, bound);
            }
            if (task.ActualStart is { } actual) es = Math.Max(0, actual);
            start[id] = es;
            finish[id] = task.ActualFinish is { } done ? Math.Max(es, done) : es + task.Duration;
        }

        var projectFinish = finish.Count == 0 ? 0 : finish.Values.Max();
        var lateFinish = new Dictionary<Guid, int>(tasks.Count);
        var result = new Dictionary<Guid, ScheduledTask>(tasks.Count);

        // Przejście wstecz: najpóźniejsze terminy.
        for (var i = order.Count - 1; i >= 0; i--)
        {
            var id = order[i];
            var duration = finish[id] - start[id];
            var lf = projectFinish;
            foreach (var link in outgoing[id])
            {
                // Następnik, który już się zaczął lub skończył, nie ogranicza początkiem bądź końcem swoich poprzedników.
                var next = byId[link.To];
                if (next.ActualFinish is not null || (next.ActualStart is not null && link.Type is (DependencyType.FS or DependencyType.SS))) continue;
                var nextFinish = lateFinish[link.To];
                var nextStart = nextFinish - (finish[link.To] - start[link.To]);
                var bound = link.Type switch
                {
                    DependencyType.FS => nextStart - link.Lag,
                    DependencyType.SS => nextStart - link.Lag + duration,
                    DependencyType.FF => nextFinish - link.Lag,
                    _ => nextFinish - link.Lag + duration
                };
                lf = Math.Min(lf, bound);
            }
            lateFinish[id] = lf;
            result[id] = new ScheduledTask(id, start[id], finish[id], lf - duration, lf, byId[id].ActualFinish is not null);
        }
        return new NetworkSchedule(result, projectFinish);
    }

    /// <summary>Algorytm Kahna. Zgłasza <see cref="CycleException"/>, gdy sieć zawiera cykl.</summary>
    private static List<Guid> TopologicalOrder(IReadOnlyCollection<NetworkTask> tasks,
        ILookup<Guid, NetworkLink> incoming, ILookup<Guid, NetworkLink> outgoing)
    {
        var degree = tasks.ToDictionary(t => t.Id, t => incoming[t.Id].Count());
        var queue = new Queue<Guid>(tasks.Where(t => degree[t.Id] == 0).Select(t => t.Id));
        var order = new List<Guid>(tasks.Count);
        while (queue.TryDequeue(out var id))
        {
            order.Add(id);
            foreach (var link in outgoing[id])
                if (--degree[link.To] == 0) queue.Enqueue(link.To);
        }
        if (order.Count != tasks.Count)
            throw new CycleException([.. degree.Where(d => d.Value > 0).Select(d => d.Key)]);
        return order;
    }
}
