using Microsoft.EntityFrameworkCore;

namespace HybridPM.Core;

/// <summary>Opis pliku. Sama zawartość leży na dysku pod losową nazwą, poza katalogiem dostępnym z przeglądarki.</summary>
public class Attachment : Entity
{
    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;
    /// <summary>Puste w dokumentach całego projektu.</summary>
    public Guid? WorkItemId { get; set; }
    public WorkItem? WorkItem { get; set; }
    public string FileName { get; set; } = "";
    public string StoredName { get; set; } = "";
    public long Size { get; set; }
    public Guid UploadedById { get; set; }
    public AppUser UploadedBy { get; set; } = null!;
    public DateTime UploadedAt { get; set; } = DateTime.UtcNow;
}

public sealed record FileStorage(string Root);

public class AttachmentService(AppDbContext db, AccessService access, AuditLog audit, ICurrentUser user, FileStorage storage)
{
    public const long MaxSize = 10 * 1024 * 1024;
    public const long MaxProjectSize = 1024 * 1024 * 1024;

    // Bez HTML, SVG i plików wykonywalnych.
    private static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf", ".doc", ".docx", ".odt", ".rtf", ".txt", ".md", ".xls", ".xlsx", ".ods", ".csv", ".ppt", ".pptx", ".odp",
        ".png", ".jpg", ".jpeg", ".gif", ".webp", ".zip", ".mpp"
    };

    public async Task<Attachment> AddAsync(Guid projectId, Guid? workItemId, string fileName, long size, Stream content)
    {
        await access.RequireEditableAsync(projectId, AccessService.Contributors);
        if (workItemId is not null && !await db.WorkItems.AnyAsync(w => w.Id == workItemId && w.ProjectId == projectId)) throw new NotFoundException();
        var name = CleanName(fileName);
        var extension = Path.GetExtension(name);
        if (size <= 0) throw new DomainException("Plik jest pusty.");
        if (size > MaxSize) throw new DomainException("Plik może mieć najwyżej 10 MB.");
        if (!Allowed.Contains(extension)) throw new DomainException($"Nie można dodać pliku typu „{extension}”. Dozwolone są dokumenty, arkusze, obrazy i archiwa ZIP.");
        if (!await MatchesAsync(extension, content)) throw new DomainException($"Zawartość pliku nie pasuje do rozszerzenia „{extension}”.");
        if (await db.Attachments.Where(a => a.ProjectId == projectId).SumAsync(a => a.Size) + size > MaxProjectSize) throw new DomainException("Pliki projektu zajmują już 1 GB. Usuń niepotrzebne.");

        var attachment = new Attachment
        {
            ProjectId = projectId, WorkItemId = workItemId, FileName = name, StoredName = Guid.NewGuid().ToString("N"), Size = size, UploadedById = user.Id
        };
        Directory.CreateDirectory(storage.Root);
        var path = PathOf(attachment);
        try
        {
            await using (var file = new FileStream(path, FileMode.CreateNew)) await content.CopyToAsync(file);
            db.Attachments.Add(attachment);
            audit.Add(projectId, workItemId, $"Dodano plik {name}");
            await db.SaveChangesAsync();
        }
        catch
        {
            File.Delete(path); // bez wpisu w bazie plik byłby osierocony
            throw;
        }
        return attachment;
    }

    public async Task<(string FileName, Stream Content)> OpenAsync(Guid id)
    {
        var attachment = await db.Attachments.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id) ?? throw new NotFoundException("Nie znaleziono pliku.");
        await access.RequireAsync(attachment.ProjectId, AccessService.Everyone);
        var path = PathOf(attachment);
        if (!File.Exists(path)) throw new NotFoundException("Pliku nie ma na serwerze.");
        return (attachment.FileName, File.OpenRead(path));
    }

    public async Task DeleteAsync(Guid id)
    {
        var attachment = await db.Attachments.FirstOrDefaultAsync(a => a.Id == id) ?? throw new NotFoundException("Nie znaleziono pliku.");
        await access.RequireEditableAsync(attachment.ProjectId, AccessService.Contributors);
        if (attachment.UploadedById != user.Id) await access.RequireAsync(attachment.ProjectId, AccessService.Managers);
        db.Attachments.Remove(attachment);
        audit.Add(attachment.ProjectId, attachment.WorkItemId, $"Usunięto plik {attachment.FileName}");
        await db.SaveChangesAsync();
        File.Delete(PathOf(attachment));
    }

    public Task<List<Attachment>> OfProjectAsync(Guid projectId) =>
        db.Attachments.AsNoTracking().Include(a => a.UploadedBy).Where(a => a.ProjectId == projectId && a.WorkItemId == null).OrderBy(a => a.FileName).ToListAsync();

    public Task<List<Attachment>> OfItemAsync(Guid workItemId) =>
        db.Attachments.AsNoTracking().Include(a => a.UploadedBy).Where(a => a.WorkItemId == workItemId).OrderBy(a => a.FileName).ToListAsync();

    /// <summary>Sprawdza początek pliku, żeby np. program nie udawał dokumentu po zmianie nazwy.</summary>
    private static async Task<bool> MatchesAsync(string extension, Stream content)
    {
        var start = new byte[12];
        var read = await content.ReadAtLeastAsync(start, start.Length, throwOnEndOfStream: false);
        content.Position = 0;
        bool Is(int at, params byte[] bytes) => read >= at + bytes.Length && start.AsSpan(at, bytes.Length).SequenceEqual(bytes);
        bool zip = Is(0, 0x50, 0x4B), ole = Is(0, 0xD0, 0xCF, 0x11, 0xE0);
        return extension.ToLowerInvariant() switch
        {
            ".pdf" => Is(0, "%PDF"u8.ToArray()),
            ".png" => Is(0, 0x89, 0x50, 0x4E, 0x47),
            ".jpg" or ".jpeg" => Is(0, 0xFF, 0xD8, 0xFF),
            ".gif" => Is(0, "GIF8"u8.ToArray()),
            ".webp" => Is(0, "RIFF"u8.ToArray()) && Is(8, "WEBP"u8.ToArray()),
            ".docx" or ".xlsx" or ".pptx" => zip || ole, // OLE: dokument zabezpieczony hasłem
            ".odt" or ".ods" or ".odp" or ".zip" => zip,
            ".doc" or ".xls" or ".ppt" or ".mpp" => ole,
            ".rtf" => Is(0, "{\\rtf"u8.ToArray()),
            _ => !Is(0, 0x4D, 0x5A) && !zip && !ole // .txt, .md, .csv
        };
    }

    private string PathOf(Attachment a) => Path.Combine(storage.Root, a.StoredName);

    private static string CleanName(string fileName)
    {
        var name = fileName.Replace('\\', '/').Split('/')[^1].Trim();
        name = string.Concat(name.Where(c => !char.IsControl(c) && !"<>:\"|?*".Contains(c)));
        if (name.Length == 0) throw new DomainException("Plik nie ma nazwy.");
        var extension = Path.GetExtension(name);
        return name.Length <= 200 ? name : name[..(200 - extension.Length)] + extension;
    }
}
