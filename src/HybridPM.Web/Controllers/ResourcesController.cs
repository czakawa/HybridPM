using HybridPM.Core;
using HybridPM.Web.Infrastructure;
using HybridPM.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HybridPM.Web.Controllers;

/// <summary>Obciążenie osób łącznie ze wszystkich aktywnych projektów.</summary>
public class ResourcesController(AppDbContext db, ICurrentUser user, ReportService reports, ResourceService resources) : AppController
{
    public async Task<IActionResult> Index(Guid? projectId, DateOnly? from, int weeks = 12)
    {
        weeks = Math.Clamp(weeks, 4, 26);
        if (from < Limits.FirstDay || from > Limits.LastDay) from = null;
        var myIds = await db.Members.Where(m => m.UserId == user.Id).Select(m => m.ProjectId).ToListAsync();
        var mine = await db.Projects.AsNoTracking().Where(p => myIds.Contains(p.Id) && p.Status == ProjectStatus.Active).OrderBy(p => p.Name).ToListAsync();
        if (projectId is not null) mine = [.. mine.Where(p => p.Id == projectId)];
        var visible = mine.Select(p => p.Id).ToList();
        // Widać tylko osoby, z którymi użytkownik pracuje w projekcie.
        var people = await db.Members.Where(m => visible.Contains(m.ProjectId)).Select(m => m.UserId).Distinct().ToListAsync();
        if (projectId is null && !people.Contains(user.Id)) people.Add(user.Id);
        var start = from ?? (mine.Count > 0 ? mine.Min(p => p.Today) : DateOnly.FromDateTime(DateTime.Now));
        var absences = await db.Absences.Where(a => a.UserId == user.Id).OrderBy(a => a.FromDate).ToListAsync();
        return View(new WorkloadPage(await reports.WorkloadAsync(people, start, weeks), start, weeks, absences, projectId,
            await db.Projects.AsNoTracking().Where(p => myIds.Contains(p.Id) && p.Status == ProjectStatus.Active).OrderBy(p => p.Name).ToListAsync()));
    }

    [HttpPost]
    public async Task<IActionResult> AddAbsence(DateOnly from, DateOnly to)
    {
        EnsureValid();
        await resources.AddAbsenceAsync(user.Id, from, to);
        return Done("Dodano nieobecność.", nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> DeleteAbsence(Guid id)
    {
        await resources.DeleteAbsenceAsync(id);
        return Done("Usunięto nieobecność.", nameof(Index));
    }
}
