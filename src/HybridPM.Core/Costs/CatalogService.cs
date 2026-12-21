using System.Globalization;
using Microsoft.EntityFrameworkCore;

namespace HybridPM.Core;

public sealed record CatalogData(string Code, string Name, string? Category, CostKind Kind, string Unit, decimal UnitPrice, string? Supplier);
public sealed record ImportResult(int Added, int Updated, List<string> Errors);

/// <summary>
/// Wspólny katalog części, usług i zestawów. Czytać mogą wszyscy, zmieniać administrator
/// oraz kierownicy projektów, bo to oni przygotowują kosztorysy.
/// </summary>
public class CatalogService(AppDbContext db, ICurrentUser user)
{
    public const int MaxImportLines = 5000;

    public async Task<bool> CanEditAsync() =>
        user.IsAdmin || await db.Members.AnyAsync(m => m.UserId == user.Id && m.Role == ProjectRole.Manager);

    private async Task RequireEditorAsync()
    {
        if (!await CanEditAsync()) throw new ForbiddenException("Katalog zmienia administrator albo kierownik projektu.");
    }

    public async Task<List<CatalogItem>> ItemsAsync(bool archived = false)
    {
        var items = await db.CatalogItems.AsNoTracking().Where(i => archived || !i.IsArchived).ToListAsync();
        return [.. items.OrderBy(i => i.Category ?? "\uffff", StringComparer.CurrentCulture).ThenBy(i => i.Name, StringComparer.CurrentCulture)];
    }

    public async Task<List<CatalogKit>> KitsAsync()
    {
        var kits = await db.CatalogKits.AsNoTracking().Include(k => k.Lines).ThenInclude(l => l.CatalogItem).ToListAsync();
        return [.. kits.OrderBy(k => k.Name, StringComparer.CurrentCulture)];
    }

    public async Task<CatalogItem> SaveItemAsync(Guid? id, CatalogData d)
    {
        await RequireEditorAsync();
        var code = Clean(d.Code, "indeks");
        var name = Clean(d.Name, "nazwę");
        var unit = string.IsNullOrWhiteSpace(d.Unit) ? "szt." : d.Unit.Trim();
        Limits.Defined(d.Kind);
        if (await db.CatalogItems.AnyAsync(i => i.Code == code && i.Id != id)) throw new DomainException($"Indeks „{code}” jest już w katalogu.");
        var item = id is null ? new CatalogItem() : await db.CatalogItems.FirstOrDefaultAsync(i => i.Id == id) ?? throw new NotFoundException();
        (item.Code, item.Name, item.Category, item.Kind, item.Unit, item.UnitPrice, item.Supplier, item.UpdatedAt) =
            (code, name, Optional(d.Category), d.Kind, unit, Limits.Money(d.UnitPrice), Optional(d.Supplier), DateTime.UtcNow);
        if (id is null) db.CatalogItems.Add(item);
        await db.SaveChangesAsync();
        return item;
    }

    public async Task ArchiveItemAsync(Guid id, bool archived)
    {
        await RequireEditorAsync();
        var item = await db.CatalogItems.FirstOrDefaultAsync(i => i.Id == id) ?? throw new NotFoundException();
        item.IsArchived = archived;
        await db.SaveChangesAsync();
    }

    /// <summary>Usuwa pozycję nieużywaną w zestawach. Kosztorysy zachowują swoją kopię nazwy i ceny.</summary>
    public async Task DeleteItemAsync(Guid id)
    {
        await RequireEditorAsync();
        var item = await db.CatalogItems.FirstOrDefaultAsync(i => i.Id == id) ?? throw new NotFoundException();
        if (await db.CatalogKitLines.AnyAsync(l => l.CatalogItemId == id))
            throw new DomainException("Pozycja należy do zestawu. Usuń ją z zestawu albo przenieś do archiwum.");
        db.CatalogItems.Remove(item);
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Wczytuje cennik wklejony z Excela (kolumny rozdzielone tabulatorem albo średnikiem):
    /// indeks, nazwa, jednostka, cena, kategoria, dostawca. Istniejący indeks jest aktualizowany.
    /// </summary>
    public async Task<ImportResult> ImportAsync(string? text)
    {
        await RequireEditorAsync();
        var lines = (text ?? "").Replace("\r", "").Split('\n').Where(l => l.Trim().Length > 0).ToList();
        if (lines.Count == 0) throw new DomainException("Wklej co najmniej jeden wiersz.");
        if (lines.Count > MaxImportLines) throw new DomainException($"Jednorazowo można wczytać najwyżej {MaxImportLines} wierszy.");
        var existing = (await db.CatalogItems.ToListAsync()).ToDictionary(i => i.Code, StringComparer.OrdinalIgnoreCase);
        int added = 0, updated = 0;
        var errors = new List<string>();
        for (var n = 0; n < lines.Count; n++)
        {
            var cells = lines[n].Split(lines[n].Contains('\t') ? '\t' : ';').Select(c => c.Trim().Trim('"').Trim()).ToArray();
            string Cell(int i) => i < cells.Length ? cells[i] : "";
            var price = ParsePrice(Cell(3));
            // Pierwszy wiersz z tekstem zamiast ceny to nagłówek.
            if (n == 0 && price is null) continue;
            var row = $"Wiersz {n + 1}";
            if (cells.Length < 4 || Cell(0).Length == 0 || Cell(1).Length == 0) { errors.Add($"{row}: potrzebne są co najmniej indeks, nazwa, jednostka i cena."); continue; }
            if (price is null or < 0 or > Limits.MaxMoney) { errors.Add($"{row}: „{Cell(3)}” nie jest poprawną ceną."); continue; }
            if (Cell(0).Length > 40 || Cell(1).Length > 200) { errors.Add($"{row}: indeks może mieć 40 znaków, a nazwa 200."); continue; }
            if (!existing.TryGetValue(Cell(0), out var item))
            {
                item = new CatalogItem { Code = Cell(0) };
                db.CatalogItems.Add(item);
                existing[item.Code] = item;
                added++;
            }
            else updated++;
            item.Name = Cell(1);
            item.Unit = Cell(2).Length == 0 ? "szt." : Cell(2)[..Math.Min(12, Cell(2).Length)];
            item.UnitPrice = Math.Round(price.Value, 2);
            item.Category = Optional(Cell(4)) is { } c ? c[..Math.Min(60, c.Length)] : item.Category;
            item.Supplier = Optional(Cell(5)) is { } s ? s[..Math.Min(120, s.Length)] : item.Supplier;
            item.IsArchived = false;
            item.UpdatedAt = DateTime.UtcNow;
        }
        if (errors.Count > 20) errors = [.. errors.Take(20), $"…oraz {errors.Count - 20} kolejnych błędów."];
        await db.SaveChangesAsync();
        return new ImportResult(added, updated, errors);
    }

    public static decimal? ParsePrice(string text)
    {
        var t = text.Replace("zł", "").Replace("PLN", "").Replace(" ", "").Replace("\u00a0", "");
        // 1.234,56 albo 1,234.56: ostatni separator jest dziesiętny.
        var last = Math.Max(t.LastIndexOf(','), t.LastIndexOf('.'));
        if (last >= 0) t = t[..last].Replace(",", "").Replace(".", "") + "." + t[(last + 1)..];
        return decimal.TryParse(t, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v) ? v : null;
    }

    // ---------- Zestawy ----------

    public async Task<CatalogKit> SaveKitAsync(Guid? id, string name, string? description)
    {
        await RequireEditorAsync();
        var kit = id is null ? new CatalogKit() : await db.CatalogKits.FirstOrDefaultAsync(k => k.Id == id) ?? throw new NotFoundException();
        kit.Name = Clean(name, "nazwę zestawu");
        kit.Description = Optional(description);
        if (id is null) db.CatalogKits.Add(kit);
        await db.SaveChangesAsync();
        return kit;
    }

    public async Task AddKitLineAsync(Guid kitId, Guid itemId, decimal quantity)
    {
        await RequireEditorAsync();
        if (!await db.CatalogKits.AnyAsync(k => k.Id == kitId)) throw new NotFoundException();
        if (!await db.CatalogItems.AnyAsync(i => i.Id == itemId)) throw new DomainException("Wybierz pozycję z katalogu.");
        var line = await db.CatalogKitLines.FirstOrDefaultAsync(l => l.KitId == kitId && l.CatalogItemId == itemId);
        if (line is null) db.CatalogKitLines.Add(new CatalogKitLine { KitId = kitId, CatalogItemId = itemId, Quantity = Limits.Quantity(quantity) });
        else line.Quantity = Limits.Quantity(line.Quantity + quantity);
        await db.SaveChangesAsync();
    }

    public async Task RemoveKitLineAsync(Guid lineId)
    {
        await RequireEditorAsync();
        var line = await db.CatalogKitLines.FirstOrDefaultAsync(l => l.Id == lineId) ?? throw new NotFoundException();
        db.CatalogKitLines.Remove(line);
        await db.SaveChangesAsync();
    }

    public async Task DeleteKitAsync(Guid id)
    {
        await RequireEditorAsync();
        var kit = await db.CatalogKits.FirstOrDefaultAsync(k => k.Id == id) ?? throw new NotFoundException();
        db.CatalogKitLines.RemoveRange(await db.CatalogKitLines.Where(l => l.KitId == id).ToListAsync());
        db.CatalogKits.Remove(kit);
        await db.SaveChangesAsync();
    }

    internal static string Clean(string? text, string what) =>
        string.IsNullOrWhiteSpace(text) ? throw new DomainException($"Podaj {what}.") : text.Trim();

    internal static string? Optional(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
