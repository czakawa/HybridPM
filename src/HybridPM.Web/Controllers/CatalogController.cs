using System.Text.Json;
using HybridPM.Core;
using HybridPM.Web.Infrastructure;
using HybridPM.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace HybridPM.Web.Controllers;

/// <summary>Wspólny katalog części, usług i zestawów, z którego buduje się kosztorysy projektów.</summary>
public class CatalogController(CatalogService catalog) : AppController
{
    public async Task<IActionResult> Index(string tab = "items", string? q = null, bool archived = false, Guid? edit = null)
    {
        var items = await catalog.ItemsAsync(true);
        var shown = items.Where(i => archived || !i.IsArchived);
        if (!string.IsNullOrWhiteSpace(q))
            shown = shown.Where(i => $"{i.Code} {i.Name} {i.Category} {i.Supplier}".Contains(q.Trim(), StringComparison.CurrentCultureIgnoreCase));
        var import = TempData["Import"] is string json ? JsonSerializer.Deserialize<ImportResult>(json) : null;
        return View(new CatalogPage([.. shown], await catalog.KitsAsync(), await catalog.CanEditAsync(), tab == "kits" ? "kits" : "items", q, archived,
            edit is null ? null : items.FirstOrDefault(i => i.Id == edit), import));
    }

    [HttpPost]
    public async Task<IActionResult> Save(Guid? id, string code, string name, string? category, CostKind kind, string unit, decimal unitPrice, string? supplier)
    {
        EnsureValid();
        var item = await catalog.SaveItemAsync(id, new CatalogData(code, name, category, kind, unit, unitPrice, supplier));
        return Done(id is null ? $"Dodano {item.Code} do katalogu." : $"Zapisano {item.Code}.", nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Archive(Guid id, bool archived)
    {
        await catalog.ArchiveItemAsync(id, archived);
        return Done(archived ? "Przeniesiono do archiwum. Pozycja nie będzie proponowana w nowych kosztorysach." : "Przywrócono pozycję.", nameof(Index), new { archived });
    }

    [HttpPost]
    public async Task<IActionResult> Delete(Guid id)
    {
        await catalog.DeleteItemAsync(id);
        return Done("Usunięto pozycję z katalogu.", nameof(Index));
    }

    [HttpPost]
    [RequestSizeLimit(2_000_000)]
    public async Task<IActionResult> Import(string? text)
    {
        var result = await catalog.ImportAsync(text);
        TempData["Import"] = JsonSerializer.Serialize(result);
        return Done($"Wczytano cennik: nowych {result.Added}, zaktualizowanych {result.Updated}{(result.Errors.Count > 0 ? ", z błędami" : "")}.", nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> SaveKit(Guid? id, string name, string? description)
    {
        EnsureValid();
        var kit = await catalog.SaveKitAsync(id, name, description);
        return Done(id is null ? $"Utworzono zestaw „{kit.Name}”. Dodaj do niego części." : "Zapisano zestaw.", nameof(Index), new { tab = "kits" });
    }

    [HttpPost]
    public async Task<IActionResult> AddKitLine(Guid kitId, Guid itemId, decimal quantity)
    {
        EnsureValid();
        await catalog.AddKitLineAsync(kitId, itemId, quantity);
        return Done("Dodano część do zestawu.", nameof(Index), new { tab = "kits" });
    }

    [HttpPost]
    public async Task<IActionResult> RemoveKitLine(Guid id)
    {
        await catalog.RemoveKitLineAsync(id);
        return Done("Usunięto część z zestawu.", nameof(Index), new { tab = "kits" });
    }

    [HttpPost]
    public async Task<IActionResult> DeleteKit(Guid id)
    {
        await catalog.DeleteKitAsync(id);
        return Done("Usunięto zestaw. Kosztorysy, do których go dodano, pozostają bez zmian.", nameof(Index), new { tab = "kits" });
    }
}
