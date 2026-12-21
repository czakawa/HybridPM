using HybridPM.Core;

namespace HybridPM.Web.Infrastructure;

/// <summary>Formatowanie wspólne dla widoków.</summary>
public static class Display
{
    public static string Pl(this DateOnly? d) => d is { } v ? v.ToString("dd.MM.yyyy") : "–";
    public static string Pl(this DateOnly d) => d.ToString("dd.MM.yyyy");
    public static string Iso(this DateOnly? d) => d is { } v ? v.ToString("yyyy-MM-dd") : "";
    public static string Iso(this DateOnly d) => d.ToString("yyyy-MM-dd");
    public static string Local(this DateTime d) => DateTime.SpecifyKind(d, DateTimeKind.Utc).ToLocalTime().ToString("dd.MM.yyyy HH:mm");
    public static string Percent(this double p) => $"{Math.Round(100 * p)}%";
    public static string Num(this double n) => n.ToString("0.##");
    /// <summary>Kwota po polsku: 12 345,67 zł.</summary>
    public static string Zl(this decimal value) => value.ToString("N2", Pl_) + " zł";
    public static string Zl(this decimal? value) => value is { } v ? v.Zl() : "–";
    public static string Qty(this decimal value) => value.ToString("0.###", Pl_);
    /// <summary>Liczba do pola formularza: z przecinkiem, bez spacji, żeby dało się ją od razu zapisać.</summary>
    public static string Input(this decimal value) => value.ToString("0.###", Pl_);
    private static readonly System.Globalization.CultureInfo Pl_ = System.Globalization.CultureInfo.GetCultureInfo("pl-PL");
    public static string Css(RiskStatus s) => s switch { RiskStatus.Open => "text-bg-warning", RiskStatus.Mitigating => "text-bg-primary", RiskStatus.Occurred => "text-bg-danger", _ => "text-bg-secondary" };

    public static string Css(PhaseMode mode) => mode == PhaseMode.Agile ? "agile" : "waterfall";

    public static string Css(PhaseStatus s) => s switch { PhaseStatus.Active => "text-bg-primary", PhaseStatus.Review => "text-bg-warning", PhaseStatus.Completed => "text-bg-success", _ => "text-bg-secondary" };
    public static string Css(Health h) => h switch { Health.Danger => "danger", Health.Warning => "warning", _ => "success" };
    public static string Css(Priority p) => p switch { Priority.Critical => "danger", Priority.High => "warning", Priority.Low => "secondary", _ => "info" };

    public static string Icon(WorkItemType t) => t switch
    {
        WorkItemType.Story => "bi-bookmark-fill text-success", WorkItemType.Bug => "bi-bug-fill text-danger", WorkItemType.Epic => "bi-lightning-fill text-warning",
        WorkItemType.Milestone => "bi-diamond-fill text-warning", WorkItemType.AgileBlock => "bi-arrow-repeat text-success", _ => "bi-check2-square text-primary"
    };

    public static string FileSize(long bytes) => bytes < 1024 * 1024 ? $"{Math.Max(1, bytes / 1024)} KB" : $"{bytes / 1048576d:0.#} MB";

    /// <summary>Polska odmiana rzeczownika przy liczbie, np. 1 dzień, 2 dni, 5 dni.</summary>
    public static string Count(int n, string one, string few, string many) => $"{n} {Word(n, one, few, many)}";

    public static string Word(int n, string one, string few, string many)
    {
        int a = Math.Abs(n), tens = a % 100, ones = a % 10;
        return a == 1 ? one : ones is >= 2 and <= 4 && tens is not (>= 12 and <= 14) ? few : many;
    }
}
