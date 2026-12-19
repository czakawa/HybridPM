namespace HybridPM.Planning;

public enum Variant { Expected, Optimistic, Pessimistic }

/// <param name="RemainingPoints">Punkty niewykonanych, oszacowanych elementów backlogu.</param>
/// <param name="ClosedSprintPoints">Wykonane punkty zamkniętych sprintów, od najstarszego.</param>
public sealed record AgilePhaseData(int RemainingPoints, IReadOnlyList<int> ClosedSprintPoints,
    double InitialVelocity, int VelocityWindow, int SprintLengthDays);

/// <summary>Liczba pozostałych sprintów w trzech wariantach. Null oznacza brak prognozy.</summary>
public sealed record AgileForecast(double Velocity, int? ExpectedSprints, int? OptimisticSprints, int? PessimisticSprints)
{
    public int? Sprints(Variant variant) => variant switch
    {
        Variant.Optimistic => OptimisticSprints,
        Variant.Pessimistic => PessimisticSprints,
        _ => ExpectedSprints
    };
}

/// <summary>Prognoza czasu fazy zwinnej na podstawie zmierzonej prędkości zespołu.</summary>
public static class AgileForecaster
{
    /// <summary>Granica przy prędkości bliskiej zera: dalsza prognoza i tak nic nie mówi.</summary>
    public const int MaxSprints = 1000;

    public static AgileForecast Forecast(AgilePhaseData data)
    {
        var window = data.ClosedSprintPoints.TakeLast(Math.Max(1, data.VelocityWindow)).ToList();
        double expected, best, worst;
        if (window.Count == 0)
            expected = best = worst = data.InitialVelocity;
        else
            (expected, best, worst) = (window.Average(), window.Max(), window.Min());

        return new AgileForecast(expected, Count(expected), Count(best), Count(worst));

        int? Count(double velocity) =>
            data.RemainingPoints <= 0 ? 0
            : velocity <= 0 ? null
            : (int)Math.Min(MaxSprints, Math.Ceiling(data.RemainingPoints / velocity - 1e-9));
    }
}
