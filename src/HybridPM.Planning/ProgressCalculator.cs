namespace HybridPM.Planning;

/// <summary>Wspólny postęp faz kaskadowych i zwinnych, w zakresie 0–1.</summary>
public static class ProgressCalculator
{
    /// <summary>Faza kaskadowa: średnia postępu ważona pracochłonnością zadań.</summary>
    public static double Waterfall(IEnumerable<(double Hours, int Percent)> tasks)
    {
        var list = tasks.ToList();
        if (list.Count == 0) return 0;
        var total = list.Sum(t => t.Hours);
        // Bez oszacowań w godzinach każde zadanie ma tę samą wagę.
        return total > 0
            ? list.Sum(t => t.Hours * t.Percent) / (100 * total)
            : list.Average(t => t.Percent) / 100d;
    }

    /// <summary>Faza zwinna: udział wykonanych punktów.</summary>
    public static double Agile(int donePoints, int totalPoints) => totalPoints <= 0 ? 0 : (double)donePoints / totalPoints;

    /// <summary>Projekt: średnia postępu faz ważona ich planowaną pracochłonnością.</summary>
    public static double Project(IEnumerable<(double Weight, double Progress)> phases)
    {
        var list = phases.ToList();
        if (list.Count == 0) return 0;
        var total = list.Sum(p => p.Weight);
        return total > 0 ? list.Sum(p => p.Weight * p.Progress) / total : list.Average(p => p.Progress);
    }
}
