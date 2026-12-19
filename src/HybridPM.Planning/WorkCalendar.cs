namespace HybridPM.Planning;

/// <summary>
/// Kalendarz dni roboczych projektu. Dni robocze są numerowane od 0,
/// gdzie 0 to pierwszy dzień roboczy nie wcześniejszy niż początek projektu.
/// </summary>
public sealed class WorkCalendar
{
    /// <summary>Około 40 lat. Dalsze terminy są obcinane, żeby błędne dane nie zatrzymały obliczeń.</summary>
    public const int MaxOffset = 10_000;

    private readonly HashSet<DateOnly> _daysOff;

    public WorkCalendar(DateOnly origin, IEnumerable<DateOnly>? extraDaysOff = null)
    {
        _daysOff = extraDaysOff is null ? [] : [.. extraDaysOff];
        Origin = NextWorkday(origin);
    }

    public DateOnly Origin { get; }

    public bool IsWorkday(DateOnly day) =>
        day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)
        && !PolishHolidays.IsHoliday(day)
        && !_daysOff.Contains(day);

    /// <summary>Ten sam dzień, jeśli jest roboczy, albo najbliższy następny.</summary>
    public DateOnly NextWorkday(DateOnly day)
    {
        while (!IsWorkday(day)) day = day.AddDays(1);
        return day;
    }

    /// <summary>Data dnia roboczego o podanym numerze.</summary>
    public DateOnly ToDate(int offset)
    {
        var day = Origin;
        for (var i = 0; i < Math.Min(offset, MaxOffset); i++) day = NextWorkday(day.AddDays(1));
        return day;
    }

    /// <summary>Numer dnia, w którym może zacząć się praca od podanej daty.</summary>
    public int StartOffset(DateOnly day) => CountWorkdays(Origin, day.AddDays(-1));

    /// <summary>Numer końca pracy, jeśli ostatnim dniem pracy jest podana data.</summary>
    public int FinishOffset(DateOnly day) => CountWorkdays(Origin, day);

    /// <summary>Liczba dni roboczych w przedziale, z oboma końcami.</summary>
    public int CountWorkdays(DateOnly from, DateOnly to)
    {
        var count = 0;
        for (var d = from; d <= to; d = d.AddDays(1))
            if (IsWorkday(d)) count++;
        return count;
    }

    /// <summary>Ostatni dzień okresu liczącego podaną liczbę dni roboczych.</summary>
    public DateOnly EndOfPeriod(DateOnly start, int workdays)
    {
        var day = NextWorkday(start);
        for (var i = 1; i < workdays; i++) day = NextWorkday(day.AddDays(1));
        return day;
    }
}

/// <summary>Dni ustawowo wolne od pracy w Polsce.</summary>
public static class PolishHolidays
{
    public static bool IsHoliday(DateOnly d)
    {
        switch (d.Month, d.Day)
        {
            case (1, 1) or (1, 6) or (5, 1) or (5, 3) or (8, 15) or (11, 1) or (11, 11) or (12, 25) or (12, 26):
                return true;
            case (12, 24):
                return d.Year >= 2025; // Wigilia jest dniem wolnym od 2025 r.
        }
        var easter = Easter(d.Year);
        return d == easter || d == easter.AddDays(1) || d == easter.AddDays(49) || d == easter.AddDays(60);
    }

    /// <summary>Data Wielkanocy (algorytm gregoriański, Meeus/Jones/Butcher).</summary>
    public static DateOnly Easter(int year)
    {
        int a = year % 19, b = year / 100, c = year % 100, d = b / 4, e = b % 4;
        int f = (b + 8) / 25, g = (b - f + 1) / 3, h = (19 * a + b - d - g + 15) % 30;
        int i = c / 4, k = c % 4, l = (32 + 2 * e + 2 * i - h - k) % 7, m = (a + 11 * h + 22 * l) / 451;
        int month = (h + l - 7 * m + 114) / 31, day = (h + l - 7 * m + 114) % 31 + 1;
        return new DateOnly(year, month, day);
    }
}
