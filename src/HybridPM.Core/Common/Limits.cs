namespace HybridPM.Core;

/// <summary>
/// Rozsądne granice danych, sprawdzane na serwerze. Bez nich jedna błędna wartość, np. rok 9999,
/// mogłaby zablokować obliczenia harmonogramu. Długości tekstów sprawdza AppDbContext.
/// </summary>
public static class Limits
{
    public static readonly DateOnly FirstDay = new(2000, 1, 1), LastDay = new(2099, 12, 31);
    public const double MaxHours = 100_000;
    public const int MaxPoints = 1000, MaxLabels = 20, LongText = 10_000;

    public static DateOnly? Date(DateOnly? value) =>
        value is { } d && (d < FirstDay || d > LastDay) ? throw new DomainException("Podaj datę z lat 2000–2099.") : value;

    public static double Hours(double value) =>
        double.IsFinite(value) && value is >= 0 and <= MaxHours ? value : throw new DomainException("Podaj od 0 do 100 000 godzin.");

    public static int? Points(int? value) =>
        value is < 0 or > MaxPoints ? throw new DomainException($"Podaj od 0 do {MaxPoints} punktów.") : value;

    public const decimal MaxMoney = 1_000_000_000m, MaxQuantity = 1_000_000m;

    /// <summary>Kwota w złotych, zaokrąglona do groszy.</summary>
    public static decimal Money(decimal value) =>
        value is >= 0 and <= MaxMoney ? Math.Round(value, 2) : throw new DomainException("Podaj kwotę od 0 do 1 000 000 000 zł.");

    public static decimal Quantity(decimal value) =>
        value is > 0 and <= MaxQuantity ? Math.Round(value, 3) : throw new DomainException("Ilość musi być większa od zera i nie większa niż 1 000 000.");

    public static T Defined<T>(T value) where T : struct, Enum =>
        Enum.IsDefined(value) ? value : throw new DomainException("Wybrano nieistniejącą wartość z listy.");
}
