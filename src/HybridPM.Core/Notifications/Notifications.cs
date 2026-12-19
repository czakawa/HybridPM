using Microsoft.EntityFrameworkCore;

namespace HybridPM.Core;

public enum NotificationKind { Assigned, Commented, DueSoon, ScheduleChanged }

public class Notification : Entity
{
    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;
    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;
    public Guid? WorkItemId { get; set; }
    public WorkItem? WorkItem { get; set; }
    public NotificationKind Kind { get; set; }
    public string Text { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReadAt { get; set; }
}

/// <summary>Powiadomienia w aplikacji. Wpis trafia do bieżącej transakcji, więc powstaje tylko razem ze zmianą, której dotyczy.</summary>
public class NotificationService(AppDbContext db, ICurrentUser user)
{
    /// <summary>Nie powiadamia osoby, która sama wykonała czynność.</summary>
    public void Add(Guid userId, Guid projectId, Guid? workItemId, NotificationKind kind, string text)
    {
        if (userId == user.Id) return;
        db.Notifications.Add(new Notification { UserId = userId, ProjectId = projectId, WorkItemId = workItemId, Kind = kind, Text = text });
    }

    /// <summary>
    /// Informuje kierowników i właścicieli produktu o nowym terminie projektu.
    /// Kolejne przesunięcia aktualizują nieprzeczytany wpis, aby seria poprawek nie zasypała skrzynki.
    /// </summary>
    public async Task ScheduleChangedAsync(Project project)
    {
        var text = $"{project.Name}: nowy oczekiwany koniec to {project.ExpectedFinish:dd.MM.yyyy}";
        var members = await db.Members.Where(m => m.ProjectId == project.Id && (m.Role == ProjectRole.Manager || m.Role == ProjectRole.ProductOwner)).ToListAsync();
        var unread = await db.Notifications.Where(n => n.ProjectId == project.Id && n.Kind == NotificationKind.ScheduleChanged && n.ReadAt == null).ToListAsync();
        foreach (var member in members.Where(m => m.UserId != user.Id))
        {
            var existing = unread.FirstOrDefault(n => n.UserId == member.UserId);
            if (existing is null) Add(member.UserId, project.Id, null, NotificationKind.ScheduleChanged, text);
            else (existing.Text, existing.CreatedAt) = (text, DateTime.UtcNow);
        }
    }

    public Task<int> UnreadCountAsync() => db.Notifications.CountAsync(n => n.UserId == user.Id && n.ReadAt == null);

    public Task<List<Notification>> LatestAsync() =>
        db.Notifications.AsNoTracking().Where(n => n.UserId == user.Id).OrderByDescending(n => n.CreatedAt).Take(100).ToListAsync();

    public async Task MarkReadAsync(Guid? id)
    {
        var list = await db.Notifications.Where(n => n.UserId == user.Id && n.ReadAt == null).ToListAsync();
        foreach (var n in list.Where(n => id is null || n.Id == id)) n.ReadAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }

    /// <summary>Przypomina osobom o zadaniach, których termin minie w ciągu dwóch dni. Każde zadanie i termin zgłasza raz.</summary>
    public async Task<int> RemindAsync()
    {
        var added = 0;
        var projects = await db.Projects.Where(p => p.Status == ProjectStatus.Active).Select(p => p.Id).ToListAsync();
        foreach (var projectId in projects)
        {
            var g = await ProjectGraph.LoadAsync(db, projectId);
            var due = ReportService.Dated(g).Where(x => x.Due >= g.Project.Today && x.Due <= g.Project.Today.AddDays(2)).ToList();
            if (due.Count == 0) continue;
            var ids = due.Select(x => x.Item.Id).ToList();
            var members = await db.Members.Where(m => m.ProjectId == projectId).Select(m => m.UserId).ToListAsync();
            var assignments = await db.Assignments.Where(a => ids.Contains(a.WorkItemId) && members.Contains(a.UserId)).ToListAsync();
            var sent = await db.Notifications.Where(n => n.ProjectId == projectId && n.Kind == NotificationKind.DueSoon).ToListAsync();
            foreach (var (item, date) in due)
                foreach (var a in assignments.Where(a => a.WorkItemId == item.Id))
                {
                    var text = $"#{item.Number} {item.Title}: termin {date:dd.MM.yyyy}";
                    if (sent.Any(n => n.UserId == a.UserId && n.WorkItemId == item.Id && n.Text == text)) continue;
                    db.Notifications.Add(new Notification { UserId = a.UserId, ProjectId = projectId, WorkItemId = item.Id, Kind = NotificationKind.DueSoon, Text = text });
                    added++;
                }
        }
        await db.SaveChangesAsync();
        return added;
    }
}
