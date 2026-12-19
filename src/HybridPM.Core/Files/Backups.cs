using System.Globalization;
using Microsoft.EntityFrameworkCore;

namespace HybridPM.Core;

/// <summary>Miejsce na kopie zapasowe. Keep to liczba zachowywanych kopii.</summary>
public sealed record BackupStorage(string Root, int Keep)
{
    public const string NameFormat = "yyyy-MM-dd_HHmmss";

    /// <summary>Gotowe kopie od najnowszej.</summary>
    public List<(string Path, DateTime At)> All()
    {
        var result = new List<(string Path, DateTime At)>();
        if (!Directory.Exists(Root)) return result;
        foreach (var path in Directory.GetDirectories(Root))
            if (DateTime.TryParseExact(Path.GetFileName(path), NameFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var at))
                result.Add((path, at));
        return [.. result.OrderByDescending(b => b.At)];
    }

    public DateTime? Latest() => All() is [var first, ..] ? first.At : null;
}

/// <summary>Kopia bazy i załączników bez zatrzymywania aplikacji.</summary>
public class BackupService(AppDbContext db, FileStorage files, BackupStorage storage)
{
    public const string DatabaseFile = "hybridpm.db";

    public async Task<string> CreateAsync(DateTime now, CancellationToken token = default)
    {
        var target = Path.Combine(storage.Root, now.ToString(BackupStorage.NameFormat, CultureInfo.InvariantCulture));
        var temporary = target + ".tmp"; // niedokończona kopia nigdy nie wygląda na gotową
        Directory.CreateDirectory(storage.Root);
        foreach (var leftover in Directory.GetDirectories(storage.Root, "*.tmp")) Directory.Delete(leftover, true);
        Directory.CreateDirectory(temporary);

        // Zwykłe skopiowanie pliku otwartej bazy mogłoby dać uszkodzoną kopię. VACUUM INTO zapisuje spójny stan.
        var file = Path.Combine(temporary, DatabaseFile);
        await db.Database.ExecuteSqlAsync($"VACUUM INTO {file}", token);

        // Załączniki po bazie, więc każdy plik wymieniony w kopii bazy, poza właśnie usuniętymi, trafi do kopii.
        var uploads = Path.Combine(temporary, "uploads");
        Directory.CreateDirectory(uploads);
        if (Directory.Exists(files.Root))
            foreach (var source in Directory.GetFiles(files.Root))
            {
                token.ThrowIfCancellationRequested();
                try { File.Copy(source, Path.Combine(uploads, Path.GetFileName(source))); }
                catch (FileNotFoundException) { } // ktoś usunął załącznik w trakcie kopiowania
            }

        Directory.Move(temporary, target);
        foreach (var old in storage.All().Skip(Math.Max(1, storage.Keep))) Directory.Delete(old.Path, true);
        return target;
    }
}
