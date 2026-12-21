using System.Globalization;
using Microsoft.EntityFrameworkCore;

namespace HybridPM.Core;

public sealed record PhaseReport(Phase Phase, (DateOnly Start, DateOnly Finish)? Dates, DateOnly? BaselineFinish, double Progress, PhaseForecast? Forecast,
    List<WorkItem> Steps, List<Sprint> Sprints, PhaseCost Cost, List<CostItem> Costs, List<Risk> Risks, List<string> Notes);

/// <summary>Raport projektu do druku lub zapisu jako PDF: liczby i ich wyjaśnienie zwykłymi słowami.</summary>
public sealed record ProjectReport(ProjectSummary Summary, CostReport Costs, List<PhaseReport> Phases, List<CriticalStep> Critical, List<CriticalStep> Near,
    int CriticalDays, string? BaselineName, List<string> Notes, bool SinglePhase, DateTime GeneratedAt, string Author)
{
    public ProjectGraph Graph => Costs.Graph;
    public Project Project => Costs.Graph.Project;
}

/// <summary>
/// Składa raport projektu albo jednej fazy. Wyjaśnienia powstają z tych samych danych, które widać
/// w aplikacji, więc raport zgadza się z Gantem, tablicą i kosztorysem w chwili wydruku.
/// </summary>
public class ProjectReportService(AppDbContext db, CostService costs, PlanningService planning, ICurrentUser user)
{
    private static readonly CultureInfo Pl = CultureInfo.GetCultureInfo("pl-PL");

    public async Task<ProjectReport> BuildAsync(Guid projectId, Guid? phaseId = null)
    {
        var c = await costs.ReportAsync(projectId); // sprawdza też, czy użytkownik należy do projektu
        var g = c.Graph;
        if (phaseId is not null && g.Phases.All(p => p.Id != phaseId)) throw new NotFoundException("Nie znaleziono fazy.");
        var baseline = await planning.LatestBaselineAsync(projectId);
        var summary = ReportService.Summarize(g, baseline?.ProjectFinish);
        var planned = baseline?.Items.ToDictionary(b => b.WorkItemId, b => b.FinishDate) ?? [];
        var critical = CriticalPath.Steps(g);
        var gates = g.Phases.Where(p => p.Gate is not null).Select(p => p.Gate!.Id).ToList();
        await db.GateCriteria.Where(x => gates.Contains(x.GateId)).ToListAsync(); // dołączają się do bramek wczytanych z projektem

        var phases = g.Phases.Where(p => phaseId is null || p.Id == phaseId).Select(p =>
        {
            var steps = g.Outline(p).Select(o => o.Item).ToList();
            var nodes = g.Items.Where(i => i.PhaseId == p.Id && g.IsNode(i)).ToList();
            DateOnly? baseFinish = nodes.Where(n => planned.ContainsKey(n.Id)).Select(n => (DateOnly?)planned[n.Id]).Max();
            var forecast = p.Mode == PhaseMode.Agile ? PlanningService.Forecast(g, p) : null;
            var phaseCosts = c.Lines.Where(l => l.PhaseId == p.Id).ToList();
            var risks = c.Risks.Where(r => r.PhaseId == p.Id).ToList();
            var pr = new PhaseReport(p, g.Dates(p), baseFinish, g.Progress(p), forecast, steps,
                [.. p.Sprints.Where(s => s.Status != SprintStatus.Planned).OrderBy(s => s.Number)],
                c.Phases.First(x => x.Phase.Id == p.Id), phaseCosts, risks, []);
            pr.Notes.AddRange(PhaseNotes(g, pr, critical));
            return pr;
        }).ToList();

        return new ProjectReport(summary, c, phases, critical, CriticalPath.Near(g), CriticalPath.Days(g, critical), baseline?.Name,
            ProjectNotes(g, summary, c, critical), phaseId is not null, DateTime.UtcNow, user.Name);
    }

    // ---------- Wyjaśnienia ----------

    internal static string D(DateOnly? d) => d?.ToString("dd.MM.yyyy") ?? "–";
    internal static string Zl(decimal v) => v.ToString("N2", Pl) + " zł";
    private static string Days(int n) => Count(n, "dzień roboczy", "dni robocze", "dni roboczych");
    private static string Count(int n, string one, string few, string many) =>
        $"{n} {(n == 1 ? one : n % 10 is >= 2 and <= 4 && n % 100 is not (>= 12 and <= 14) ? few : many)}";

    private static int Workdays(ProjectGraph g, DateOnly from, DateOnly to) =>
        to > from ? g.Calendar.CountWorkdays(from.AddDays(1), to) : -g.Calendar.CountWorkdays(to.AddDays(1), from);

    public static List<string> ProjectNotes(ProjectGraph g, ProjectSummary s, CostReport c, List<CriticalStep> critical)
    {
        var p = g.Project;
        var notes = new List<string>();
        var waterfall = g.Phases.Count(x => x.Mode == PhaseMode.Waterfall);
        var agile = g.Phases.Count - waterfall;
        notes.Add($"Projekt ma stan „{Names.Of(p.Status).ToLower()}”, a raport opisuje go na dzień {D(p.Today)}. " +
                  $"Podejście jest {Names.Of(s.Approach).ToLower()}: faz kaskadowych {waterfall}, zwinnych {agile}.");
        notes.Add($"Wykonano {Math.Round(100 * s.Progress)}% pracy. Postęp projektu to średnia postępów faz ważona ich planowaną pracochłonnością.");

        if (p.ExpectedFinish is { } e)
        {
            var text = $"Oczekiwany koniec projektu to {D(e)}";
            if (s.BaselineFinish is { } b)
                text += s.DelayDays > 0 ? $", czyli {Days(s.DelayDays)} później niż w planie bazowym ({D(b)})."
                    : s.DelayDays < 0 ? $", czyli {Days(-s.DelayDays)} wcześniej niż w planie bazowym ({D(b)})." : $", tak jak w planie bazowym.";
            else text += ". Nie zapisano planu bazowego, więc nie ma z czym porównać terminu.";
            if (p.OptimisticFinish != p.PessimisticFinish)
                text += $" Zależnie od tempa sprintów koniec może wypaść między {D(p.OptimisticFinish)} a {D(p.PessimisticFinish)}.";
            notes.Add(text);
            if (p.Deadline is { } d)
                notes.Add(e <= d ? $"Termin końcowy {D(d)} jest zachowany z zapasem {Days(Math.Max(0, Workdays(g, e, d)))}."
                    : $"Termin końcowy {D(d)} zostanie przekroczony o {Days(Workdays(g, d, e))}, jeśli nic się nie zmieni.");
        }
        // Przekroczenie terminu opisuje już zdanie wyżej.
        if (!(s.Health == Health.Danger && p.Deadline is not null)) notes.Add($"Ocena ogólna: {s.HealthReason.ToLower()}.");
        if (s.OverdueItems > 0) notes.Add($"Elementów po terminie: {s.OverdueItems}. Sprawdź je na pulpicie lub tablicy.");

        if (critical.Count > 0)
        {
            var next = critical.FirstOrDefault(x => x.Item.ActualStart is null) ?? critical[0];
            notes.Add($"Ścieżka krytyczna ma {Count(critical.Count, "krok", "kroki", "kroków")} bez zapasu czasu; ich opóźnienie przesuwa koniec projektu. " +
                      $"Najbliższy z nich: #{next.Item.Number} {next.Item.Title}, od {D(next.Item.PlannedStart)}.");
        }

        if (c.Lines.Count > 0)
        {
            var total = c.Planned + c.Reserve;
            var text = $"Kosztorys wynosi {Zl(c.Planned)}, poniesiono {Zl(c.Incurred)} ({(c.Planned == 0 ? 0 : Math.Round(100 * c.Incurred / c.Planned))}%). " +
                       $"Z rezerwą na ryzyko ({Zl(c.Reserve)}) to {Zl(total)}";
            text += c.Budget is { } budget
                ? total <= budget ? $", czyli mieści się w budżecie {Zl(budget)}; zostaje {Zl(budget - total)}." : $", czyli przekracza budżet {Zl(budget)} o {Zl(total - budget)}."
                : ". Budżet projektu nie został ustalony.";
            notes.Add(text);
        }
        else notes.Add(c.Budget is { } b2 ? $"Budżet wynosi {Zl(b2)}, ale kosztorys jest pusty." : "Projekt nie ma kosztorysu ani budżetu.");

        var active = c.Risks.Where(r => r.IsActive).ToList();
        if (active.Count > 0)
        {
            var top = active.OrderByDescending(r => r.Score).ThenByDescending(r => r.Exposure).First();
            notes.Add($"Aktywnych ryzyk: {active.Count}, w tym wysokich: {active.Count(r => r.Level == "high")}. " +
                      $"Największe: R{top.Number} „{top.Title}” (prawdopodobieństwo {top.Probability} × wpływ {top.Impact} = {top.Score}).");
        }
        else notes.Add("Nie ma aktywnych ryzyk w rejestrze.");
        return notes;
    }

    private static List<string> PhaseNotes(ProjectGraph g, PhaseReport r, List<CriticalStep> critical)
    {
        var p = r.Phase;
        var notes = new List<string>();
        var when = r.Dates is { } d ? $" Trwa od {D(d.Start)} do {D(d.Finish)} ({Days(g.Calendar.CountWorkdays(d.Start, d.Finish))})." : " Nie ma jeszcze dat.";
        if (r.BaselineFinish is { } bf && r.Dates is { } dd && dd.Finish != bf)
        {
            var shift = Workdays(g, bf, dd.Finish);
            when += shift > 0 ? $" Kończy się {Days(shift)} później niż w planie bazowym ({D(bf)})." : $" Kończy się {Days(-shift)} wcześniej niż w planie bazowym ({D(bf)}).";
        }
        notes.Add($"Faza {Names.Of(p.Mode).ToLower()}, stan „{Names.Of(p.Status).ToLower()}”.{when}");

        if (p.Mode == PhaseMode.Waterfall)
        {
            var tasks = g.Leaves(p.Id).Where(i => i.Type == WorkItemType.Task).ToList();
            var crit = critical.Count(x => x.Phase.Id == p.Id);
            notes.Add($"Postęp {Math.Round(100 * r.Progress)}% liczony z procentu wykonania zadań ważonego ich godzinami. " +
                      $"Zadań: {tasks.Count}, zakończonych: {tasks.Count(t => t.PercentComplete == 100)}, na ścieżce krytycznej: {crit}.");
        }
        else if (r.Forecast is { } f)
        {
            var closed = r.Sprints.Count(s => s.Status == SprintStatus.Closed);
            var text = $"Postęp {Math.Round(100 * r.Progress)}% liczony z punktów historyjek: wykonano {f.TotalPoints - f.RemainingPoints} z {f.TotalPoints} pkt. ";
            text += closed > 0 ? $"Po {(closed == 1 ? "1 zamkniętym sprincie" : $"{closed} zamkniętych sprintach")} średnia prędkość to {f.Forecast.Velocity:0.#} pkt na sprint. "
                : $"Nie zamknięto jeszcze sprintu, więc prognoza używa prędkości zakładanej {f.Forecast.Velocity:0.#} pkt. ";
            if (p.Status != PhaseStatus.Completed && f.Forecast.ExpectedSprints is { } n)
                text += $"Do końca fazy potrzeba około {Count(n, "sprintu", "sprintów", "sprintów")} po {Days(p.SprintLengthDays)}" +
                        (f.Forecast.PessimisticSprints is { } w && w != n ? $", pesymistycznie {w}" : "") + ". Z tego wynika koniec fazy na Gantcie.";
            notes.Add(text.Trim());
            if (f.Warning is not null && p.Status != PhaseStatus.Completed) notes.Add(f.Warning);
        }

        if (p.Gate is { } gate)
            notes.Add(gate.Decision == GateDecision.Pending
                ? $"Bramka odbioru czeka na decyzję; spełnione warunki: {gate.Criteria.Count(x => x.IsMet)} z {gate.Criteria.Count}."
                : $"Bramka odbioru: {Names.Of(gate.Decision).ToLower()}{(gate.DecidedAt is { } at ? $" {at:dd.MM.yyyy}" : "")}{(gate.Justification is { Length: > 0 } j ? $" ({j})" : "")}.");

        if (r.Costs.Count > 0 || r.Cost.Reserve > 0)
            notes.Add($"Koszty fazy: plan {Zl(r.Cost.Planned)}, poniesiono {Zl(r.Cost.Incurred)}" +
                      (r.Cost.Reserve > 0 ? $", rezerwa na ryzyka fazy {Zl(r.Cost.Reserve)}." : "."));
        var active = r.Risks.Where(x => x.IsActive).ToList();
        if (active.Count > 0) notes.Add($"Aktywne ryzyka fazy: {string.Join(", ", active.Select(x => $"R{x.Number} {x.Title}"))}.");
        return notes;
    }
}
