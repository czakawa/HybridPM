using System.Globalization;
using System.Text;
using System.Text.Json;
using HybridPM.Core;
using HybridPM.Web.Infrastructure;
using HybridPM.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HybridPM.Web.Controllers;

/// <summary>Kosztorys projektu: koszty w fazach i krokach, budżet, krzywa kosztów i rezerwa na ryzyko.</summary>
public class CostsController(AppDbContext db, AccessService access, CostService costs, CatalogService catalog) : ProjectController(db, access)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<IActionResult> Index(Guid id, Guid? item, Guid? edit)
    {
        await OpenAsync(id, "costs");
        var r = await costs.ReportAsync(id);
        var chart = new
        {
            budget = r.Budget, reserve = r.Reserve,
            phases = r.Phases.Select(p => new { name = p.Phase.Name, mode = Display.Css(p.Phase.Mode), planned = p.Planned - p.Incurred, incurred = p.Incurred, reserve = p.Reserve }),
            curve = r.Curve.Select(c => new { day = c.Day.Pl(), planned = c.Planned, incurred = c.Incurred }),
            today = r.Graph.Project.Today.Pl()
        };
        return View(new CostsPage(r, await catalog.ItemsAsync(), await catalog.KitsAsync(), item, edit, JsonSerializer.Serialize(chart, JsonOptions)));
    }

    /// <summary>Jeden formularz na trzy źródła kosztu: pozycję z katalogu, cały zestaw albo wpis ręczny.</summary>
    [HttpPost]
    public async Task<IActionResult> Add(Guid id, string source, string? target, Guid? catalogItemId, Guid? kitId, decimal? quantity,
        CostKind kind, string? code, string? name, string? unit, decimal? unitPrice, string? group)
    {
        EnsureValid();
        var (phaseId, workItemId) = Target(target);
        string message;
        switch (source)
        {
            case "kit":
                var n = await costs.AddKitAsync(id, phaseId, workItemId, kitId ?? throw new DomainException("Wybierz zestaw."), quantity ?? 1, group);
                message = $"Dodano zestaw: {Display.Count(n, "pozycja", "pozycje", "pozycji")}.";
                break;
            case "catalog":
                var line = await costs.AddFromCatalogAsync(id, phaseId, workItemId, catalogItemId ?? throw new DomainException("Wybierz pozycję z katalogu."), quantity ?? 1);
                message = $"Dodano {line.Name}: {line.Amount.Zl()}.";
                break;
            default:
                var manual = await costs.AddLineAsync(id, new CostLine(phaseId, workItemId, kind, code, name ?? "", unit ?? "szt.", quantity ?? 1, unitPrice ?? 0));
                message = $"Dodano {manual.Name}: {manual.Amount.Zl()}.";
                break;
        }
        return Done(message, nameof(Index), new { id, item = workItemId });
    }

    [HttpPost]
    public async Task<IActionResult> Update(Guid id, Guid lineId, decimal quantity, decimal unitPrice, string? target)
    {
        EnsureValid();
        var (phaseId, workItemId) = Target(target);
        await costs.UpdateLineAsync(lineId, quantity, unitPrice, workItemId, phaseId);
        return Done("Zapisano koszt.", nameof(Index), new { id });
    }

    /// <summary>Lista „gdzie naliczyć koszt”: p:&lt;id fazy&gt; albo i:&lt;id kroku&gt;.</summary>
    private static (Guid? Phase, Guid? Item) Target(string? target) =>
        target?.Length > 2 && Guid.TryParse(target[2..], out var guid) ? target[0] == 'i' ? (null, guid) : (guid, null) : throw new DomainException("Wybierz fazę albo krok projektu.");

    [HttpPost]
    public async Task<IActionResult> Incurred(Guid id, Guid lineId, DateOnly? day, bool undo)
    {
        EnsureValid();
        await costs.SetIncurredAsync(lineId, undo ? null : day ?? DateOnly.FromDateTime(DateTime.Now));
        return Done(undo ? "Koszt wrócił do planowanych." : "Oznaczono koszt jako poniesiony.", nameof(Index), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> Delete(Guid id, Guid lineId)
    {
        await costs.DeleteLineAsync(lineId);
        return Done("Usunięto koszt.", nameof(Index), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> RefreshPrices(Guid id)
    {
        var n = await costs.RefreshPricesAsync(id);
        return Done(n == 0 ? "Ceny są aktualne." : $"Zaktualizowano ceny: {Display.Count(n, "pozycja", "pozycje", "pozycji")}.", nameof(Index), new { id });
    }

    /// <summary>Kosztorys do Excela: CSV ze średnikami i polskim formatem liczb.</summary>
    public async Task<IActionResult> Export(Guid id)
    {
        var (g, _) = await OpenAsync(id, "costs");
        var r = await costs.ReportAsync(id);
        var pl = CultureInfo.GetCultureInfo("pl-PL");
        var csv = new StringBuilder("Faza;Krok;Zestaw;Rodzaj;Indeks;Nazwa;Ilość;Jednostka;Cena jedn.;Wartość;Potrzebne od;Poniesiono\r\n");
        static string Cell(string? s) => s is null ? "" : s.IndexOfAny([';', '"', '\n', '\r']) >= 0 || s.StartsWith('=') || s.StartsWith('+') || s.StartsWith('-') || s.StartsWith('@')
            ? "\"" + (s.StartsWith('=') || s.StartsWith('+') || s.StartsWith('-') || s.StartsWith('@') ? "'" : "") + s.Replace("\"", "\"\"") + "\"" : s;
        foreach (var l in r.Lines)
            csv.Append(string.Join(';', Cell(l.Phase.Name), Cell(l.WorkItem is { } w ? $"#{w.Number} {w.Title}" : ""), Cell(l.Group), Names.Of(l.Kind), Cell(l.Code), Cell(l.Name),
                l.Quantity.ToString("0.###", pl), Cell(l.Unit), l.UnitPrice.ToString("0.00", pl), l.Amount.ToString("0.00", pl), CostService.PlannedDay(r.Graph, l).Pl(), l.IncurredOn.Pl() is "–" ? "" : l.IncurredOn.Pl())).Append("\r\n");
        csv.Append($";;;;;Razem;;;;{r.Planned.ToString("0.00", pl)};;\r\n;;;;;Rezerwa na ryzyko;;;;{r.Reserve.ToString("0.00", pl)};;\r\n");
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray();
        return File(bytes, "text/csv; charset=utf-8", $"kosztorys-{g.Project.Code}.csv");
    }
}
