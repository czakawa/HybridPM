using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Microsoft.EntityFrameworkCore;

namespace HybridPM.Core;

/// <summary>Prawa osoby wynikające z RODO: kopia danych i ich usunięcie.</summary>
public class PersonalDataService(AppDbContext db, ICurrentUser user, AuditLog audit)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Encoder = JavaScriptEncoder.Create(UnicodeRanges.All) };

    /// <summary>Kopia danych osoby w formacie JSON. Pobiera ją sama osoba albo administrator.</summary>
    public async Task<byte[]> ExportAsync(Guid userId)
    {
        if (userId != user.Id && !user.IsAdmin) throw new ForbiddenException("Dane może pobrać ta osoba albo administrator.");
        var u = await FindAsync(userId);
        var members = await db.Members.AsNoTracking().Include(m => m.Project).Where(m => m.UserId == userId).ToListAsync();
        var assignments = await db.Assignments.AsNoTracking().Include(a => a.WorkItem).Where(a => a.UserId == userId).ToListAsync();
        var allocations = await db.Allocations.AsNoTracking().Include(a => a.Phase).Where(a => a.UserId == userId).ToListAsync();
        var absences = await db.Absences.AsNoTracking().Where(a => a.UserId == userId).ToListAsync();
        var comments = await db.Comments.AsNoTracking().Include(c => c.WorkItem).Where(c => c.AuthorId == userId).ToListAsync();
        var files = await db.Attachments.AsNoTracking().Where(a => a.UploadedById == userId).ToListAsync();
        var history = await db.AuditEvents.AsNoTracking().Where(a => a.ActorId == userId).OrderBy(a => a.At).ToListAsync();
        return JsonSerializer.SerializeToUtf8Bytes(new
        {
            przygotowano = DateTime.UtcNow,
            konto = new { u.DisplayName, u.Email, u.HoursPerDay, u.IsAdmin, u.IsActive },
            projekty = members.Select(m => new { m.Project.Code, m.Project.Name, rola = Names.Of(m.Role) }),
            przydzialy = assignments.Select(a => new { numer = a.WorkItem.Number, a.WorkItem.Title, a.Hours }),
            zaangazowanie = allocations.Select(a => new { faza = a.Phase.Name, a.Percent }),
            nieobecnosci = absences.Select(a => new { a.FromDate, a.ToDate }),
            komentarze = comments.Select(c => new { zadanie = c.WorkItem.Title, c.Text, c.CreatedAt }),
            pliki = files.Select(f => new { f.FileName, f.UploadedAt }),
            czynnosci = history.Select(h => new { h.At, h.Action })
        }, Json);
    }

    /// <summary>Usuwa dane osoby. Historia projektów zachowuje jej identyfikator i pseudonim.</summary>
    public async Task AnonymizeAsync(Guid userId)
    {
        if (!user.IsAdmin) throw new ForbiddenException("Dane osoby może usunąć tylko administrator.");
        if (userId == user.Id) throw new DomainException("Nie możesz zanonimizować własnego konta.");
        var u = await FindAsync(userId);
        if (await db.Members.AnyAsync(m => m.UserId == userId && m.Role == ProjectRole.Manager))
            throw new DomainException("Ta osoba jest kierownikiem projektu. Najpierw przekaż projekt komuś innemu.");

        await using var tx = await db.Database.BeginTransactionAsync();
        var oldName = u.DisplayName;
        var alias = $"Osoba {userId.ToString("N")[^6..]}";
        // Nazwisko występuje też w treści wpisów, np. o składzie zespołu.
        foreach (var e in await db.AuditEvents.Where(a => a.ActorId == userId || a.Action.Contains(oldName)).ToListAsync())
        {
            if (e.ActorId == userId) e.ActorName = alias;
            e.Action = e.Action.Replace(oldName, alias);
        }
        foreach (var n in await db.Notifications.Where(n => n.Text.Contains(oldName)).ToListAsync()) n.Text = n.Text.Replace(oldName, alias);
        db.Notifications.RemoveRange(await db.Notifications.Where(n => n.UserId == userId).ToListAsync());
        db.Absences.RemoveRange(await db.Absences.Where(a => a.UserId == userId).ToListAsync());
        (u.DisplayName, u.Email, u.PasswordHash, u.IsActive, u.IsAdmin, u.AnonymizedAt) = (alias, $"{userId:N}@anonim.invalid", null, false, false, DateTime.UtcNow);
        (u.NormalizedEmail, u.SecurityStamp) = (u.Email.ToUpperInvariant(), Guid.NewGuid().ToString("N"));
        audit.Add(null, userId, $"Zanonimizowano konto: {alias}");
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    private async Task<AppUser> FindAsync(Guid id) =>
        await db.Users.FirstOrDefaultAsync(u => u.Id == id && u.AnonymizedAt == null) ?? throw new NotFoundException("Nie znaleziono konta.");
}
