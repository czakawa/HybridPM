using HybridPM.Core;
using HybridPM.Web.Infrastructure;
using HybridPM.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HybridPM.Web.Controllers;

/// <summary>Okno karty, wspólne dla tablicy, backlogu, harmonogramu i pulpitu.</summary>
public class WorkItemsController(AppDbContext db, AccessService access, WorkItemService items, AttachmentService files, ICurrentUser user) : ProjectController(db, access)
{
    public async Task<IActionResult> Card(Guid id)
    {
        var item = await items.GetAsync(id);
        var role = await Access.RoleAsync(item.ProjectId) ?? throw new NotFoundException();
        var links = await Db.Dependencies.AsNoTracking().Include(d => d.Predecessor).Include(d => d.Successor).Where(d => d.PredecessorId == id || d.SuccessorId == id).ToListAsync();
        var related = await Db.ItemLinks.AsNoTracking().Include(l => l.Source).Include(l => l.Target).Where(l => l.SourceId == id || l.TargetId == id).ToListAsync();
        var isOpen = item.Project.Status is not (ProjectStatus.Archived or ProjectStatus.Completed);
        return PartialView("_Card", new CardPage(item, role, isOpen,
            item.IsWaterfall && await Db.WorkItems.AnyAsync(w => w.ParentId == id),
            await Db.WorkItems.AsNoTracking().Where(w => w.PhaseId == item.PhaseId && w.Type == WorkItemType.Epic).OrderBy(w => w.Title).ToListAsync(),
            await Db.Columns.AsNoTracking().Where(c => c.ProjectId == item.ProjectId).OrderBy(c => c.Position).ToListAsync(),
            await Db.Members.AsNoTracking().Include(m => m.User).Where(m => m.ProjectId == item.ProjectId && m.Role != ProjectRole.Viewer).ToListAsync(),
            [.. links.Select(l => (l, l.SuccessorId == id ? l.Predecessor : l.Successor, l.SuccessorId == id))],
            [.. related.Select(l => (l, l.SourceId == id ? l.Target : l.Source, l.TargetId == id))],
            new FilesPanel(item.ProjectId, id, await files.OfItemAsync(id), isOpen && role != ProjectRole.Viewer, role == ProjectRole.Manager, user.Id),
            await Db.AuditEvents.AsNoTracking().Where(a => a.EntityId == id).OrderByDescending(a => a.At).Take(15).ToListAsync(),
            await Db.CostItems.AsNoTracking().Where(c => c.WorkItemId == id).ToListAsync()));
    }

    [HttpPost]
    public async Task<IActionResult> Save(Guid id, string title, string? description, Priority priority, DateOnly? dueDate, int? storyPoints, double? estimateHours, Guid? parentId, string? labels, int version)
    {
        EnsureValid();
        await items.UpdateAsync(id, new CardData(title, description, priority, dueDate, storyPoints, estimateHours ?? 0, parentId, labels, version));
        return Json(new { message = "Zapisano kartę." });
    }

    [HttpPost] public async Task<IActionResult> Comment(Guid id, string text) { EnsureValid(); await items.CommentAsync(id, text); return Json(new { ok = true }); }
    [HttpPost] public async Task<IActionResult> AddCheck(Guid id, string text) { EnsureValid(); await items.AddChecklistItemAsync(id, text); return Json(new { ok = true }); }
    [HttpPost] public async Task<IActionResult> ToggleCheck(Guid id) { await items.ToggleChecklistItemAsync(id); return Json(new { ok = true }); }
    [HttpPost] public async Task<IActionResult> DeleteCheck(Guid id) { await items.DeleteChecklistItemAsync(id); return Json(new { ok = true }); }
    [HttpPost] public async Task<IActionResult> Assign(Guid id, Guid userId, double? hours) { EnsureValid(); await items.AssignAsync(id, userId, hours ?? 0); return Json(new { ok = true }); }
    [HttpPost] public async Task<IActionResult> Unassign(Guid id, Guid userId) { await items.UnassignAsync(id, userId); return Json(new { ok = true }); }
    [HttpPost] public async Task<IActionResult> Link(Guid id, int number, ItemLinkKind kind) { EnsureValid(); await items.LinkAsync(id, number, kind); return Json(new { ok = true }); }
    [HttpPost] public async Task<IActionResult> Unlink(Guid id) { await items.UnlinkAsync(id); return Json(new { ok = true }); }
    [HttpPost] public async Task<IActionResult> Delete(Guid id) { await items.DeleteAsync(id); return Json(new { message = "Usunięto element.", close = true }); }
}
