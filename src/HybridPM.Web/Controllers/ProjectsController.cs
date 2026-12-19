using System.Text;
using HybridPM.Core;
using HybridPM.Web.Infrastructure;
using HybridPM.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HybridPM.Web.Controllers;

public class ProjectsController(AppDbContext db, AccessService access, ProjectService projects, ReportService reports, ResourceService resources, DemoSeeder demo, AttachmentService files, ICurrentUser user)
    : ProjectController(db, access)
{
    public async Task<IActionResult> Index(bool archived = false)
    {
        var list = new List<ProjectSummary>();
        foreach (var g in await reports.MyProjectsAsync(archived)) list.Add(await reports.SummaryAsync(g));
        ViewData["Archived"] = archived;
        return View(list);
    }

    public IActionResult Create() => View(new ProjectModel());

    [HttpPost]
    public async Task<IActionResult> Create(ProjectModel model)
    {
        if (!ModelState.IsValid) return View(model);
        try { return RedirectToAction(nameof(Details), new { id = await projects.CreateAsync(model.ToData(), model.Template) }); }
        catch (DomainException e) { ModelState.AddModelError("", e.Message); return View(model); }
    }

    [HttpPost]
    public async Task<IActionResult> CreateDemo()
    {
        var number = 1;
        while (true)
        {
            var code = number == 1 ? "PORTAL" : $"PORTAL{number}";
            if (!await Db.Projects.AnyAsync(p => p.Code == code)) return RedirectToAction(nameof(Details), new { id = await demo.CreateAsync(code) });
            number++;
        }
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var (g, nav) = await OpenAsync(id, "overview");
        var gateIds = g.Phases.Where(p => p.Gate is not null).Select(p => p.Gate!.Id).ToList();
        var criteria = (await Db.GateCriteria.AsNoTracking().Where(c => gateIds.Contains(c.GateId)).OrderBy(c => c.Position).ToListAsync())
            .GroupBy(c => c.GateId).ToDictionary(x => x.Key, x => x.ToList());
        return View(new ProjectPage(g, await reports.SummaryAsync(g),
            [.. g.Phases.Where(p => p.Mode == PhaseMode.Agile).Select(p => PlanningService.Forecast(g, p))],
            await MembersAsync(id), criteria,
            new FilesPanel(id, null, await files.OfProjectAsync(id), nav.CanContribute, nav.Role == ProjectRole.Manager, user.Id),
            await Db.AuditEvents.AsNoTracking().Where(a => a.ProjectId == id).OrderByDescending(a => a.At).Take(8).ToListAsync()));
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var (g, _) = await OpenAsync(id, "overview");
        await Access.RequireAsync(id, AccessService.Managers);
        var p = g.Project;
        return View(new ProjectModel
        {
            Name = p.Name, Code = p.Code, Description = p.Description, StartDate = p.StartDate, Deadline = p.Deadline,
            StatusDate = p.StatusDate, Priority = p.Priority, Budget = p.Budget
        });
    }

    [HttpPost]
    public async Task<IActionResult> Edit(Guid id, ProjectModel model)
    {
        if (ModelState.IsValid)
            try
            {
                await projects.UpdateAsync(id, model.ToData());
                return Done("Zapisano dane projektu.", nameof(Details), new { id });
            }
            catch (DomainException e) { ModelState.AddModelError("", e.Message); }
        await OpenAsync(id, "overview");
        return View(model);
    }

    [HttpPost]
    public async Task<IActionResult> SetStatus(Guid id, ProjectStatus status)
    {
        EnsureValid();
        await projects.SetStatusAsync(id, status);
        return Done($"Status projektu: {Names.Of(status)}.", nameof(Details), new { id });
    }

    // ---------- Zespół ----------

    public async Task<IActionResult> Team(Guid id)
    {
        var (g, _) = await OpenAsync(id, "team");
        var members = await MembersAsync(id);
        var ids = members.Select(m => m.UserId).ToList();
        var phases = g.Phases.Where(p => p.Mode == PhaseMode.Agile).ToList();
        var phaseIds = phases.Select(p => p.Id).ToList();
        return View(new TeamPage(g.Project, members,
            await Db.Users.Where(u => u.IsActive && !ids.Contains(u.Id)).OrderBy(u => u.DisplayName).ToListAsync(), phases,
            await Db.Allocations.Where(a => phaseIds.Contains(a.PhaseId)).ToListAsync()));
    }

    [HttpPost]
    public async Task<IActionResult> SetMember(Guid id, Guid userId, ProjectRole role)
    {
        EnsureValid();
        await projects.SetMemberAsync(id, userId, role);
        return Done("Zapisano skład zespołu.", nameof(Team), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> RemoveMember(Guid id, Guid userId)
    {
        await projects.RemoveMemberAsync(id, userId);
        return Done("Osoba została usunięta z zespołu.", nameof(Team), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> Allocate(Guid id, Guid phaseId, Guid userId, int percent)
    {
        EnsureValid();
        await resources.AllocateAsync(phaseId, userId, percent);
        return Done("Zapisano wymiar zaangażowania.", nameof(Team), new { id });
    }

    // ---------- Fazy ----------

    public async Task<IActionResult> AddPhase(Guid id)
    {
        await OpenAsync(id, "overview");
        await Access.RequireAsync(id, AccessService.Managers);
        return View("Phase", new PhaseModel { ProjectId = id });
    }

    public async Task<IActionResult> Phase(Guid id)
    {
        var phase = await Db.Phases.AsNoTracking().Include(p => p.Gate).ThenInclude(x => x!.Criteria).FirstOrDefaultAsync(p => p.Id == id) ?? throw new NotFoundException();
        await OpenAsync(phase.ProjectId, "overview");
        await Access.RequireAsync(phase.ProjectId, AccessService.Managers);
        return View(new PhaseModel
        {
            Id = id, ProjectId = phase.ProjectId, Name = phase.Name, Mode = phase.Mode, PlannedEffort = phase.PlannedEffort, SprintLengthDays = phase.SprintLengthDays,
            InitialVelocity = phase.InitialVelocity, VelocityWindow = phase.VelocityWindow, HasGate = phase.Gate is not null, GateIsBlocking = phase.Gate?.IsBlocking ?? true,
            Criteria = string.Join('\n', phase.Gate?.Criteria.OrderBy(c => c.Position).Select(c => c.Text) ?? []), CanChangeMode = phase.Status == PhaseStatus.Planned
        });
    }

    [HttpPost]
    public async Task<IActionResult> SavePhase(PhaseModel model)
    {
        if (ModelState.IsValid)
            try
            {
                if (model.Id is { } id) await projects.UpdatePhaseAsync(id, model.ToData());
                else await projects.AddPhaseAsync(model.ProjectId, model.ToData());
                return Done("Zapisano fazę.", nameof(Details), new { id = model.ProjectId });
            }
            catch (DomainException e) { ModelState.AddModelError("", e.Message); }
        await OpenAsync(model.ProjectId, "overview");
        return View("Phase", model);
    }

    [HttpPost]
    public async Task<IActionResult> DeletePhase(Guid id, Guid projectId)
    {
        await projects.DeletePhaseAsync(id);
        return Done("Usunięto fazę.", nameof(Details), new { id = projectId });
    }

    [HttpPost]
    public async Task<IActionResult> StartPhase(Guid id, Guid projectId)
    {
        await projects.StartPhaseAsync(id);
        return Done("Faza rozpoczęta.", nameof(Details), new { id = projectId });
    }

    [HttpPost]
    public async Task<IActionResult> FinishPhase(Guid id, Guid projectId)
    {
        await projects.FinishPhaseAsync(id);
        return Done("Faza zgłoszona do odbioru.", nameof(Details), new { id = projectId });
    }

    [HttpPost]
    public async Task<IActionResult> Decide(Guid id, Guid projectId, GateDecision decision, string? justification, Guid[]? met)
    {
        EnsureValid();
        await projects.DecideAsync(id, decision, justification, met ?? []);
        return Done($"Decyzja zapisana: {Names.Of(decision).ToLower()}.", nameof(Details), new { id = projectId });
    }

    // ---------- Historia i eksport ----------

    public async Task<IActionResult> History(Guid id, int page = 1)
    {
        await OpenAsync(id, "history");
        page = Math.Clamp(page, 1, 100_000);
        var events = await Db.AuditEvents.AsNoTracking().Where(a => a.ProjectId == id).OrderByDescending(a => a.At).Skip((page - 1) * 50).Take(51).ToListAsync();
        return View(new HistoryPage([.. events.Take(50)], page, events.Count > 50));
    }

    /// <summary>Zadania projektu jako CSV ze średnikami, tak jak otwiera je polski Excel.</summary>
    public async Task<IActionResult> Export(Guid id)
    {
        var (g, _) = await OpenAsync(id, "overview");
        static string Cell(object? value)
        {
            var text = value?.ToString() ?? "";
            if (text.Length > 0 && "=+-@".Contains(text[0]) && !double.TryParse(text, out _)) text = "'" + text; // ochrona przed formułami w arkuszu
            return $"\"{text.Replace("\"", "\"\"")}\"";
        }
        var csv = new StringBuilder("Nr;Faza;Metodyka;Typ;Nazwa;Stan;Czas (dni);Punkty;Początek;Koniec;Postęp (%);Zapas (dni);Krytyczne\r\n");
        foreach (var phase in g.Phases)
            foreach (var i in g.Items.Where(i => i.PhaseId == phase.Id).OrderBy(i => i.Number))
                csv.AppendJoin(';', new object?[]
                {
                    i.Number, phase.Name, Names.Of(phase.Mode), Names.Of(i.Type), i.Title, g.Columns.First(c => c.Id == i.ColumnId).Name,
                    i.IsBacklogItem || i.Type == WorkItemType.Epic ? null : i.DurationDays, i.StoryPoints, i.PlannedStart?.Iso(), i.PlannedFinish?.Iso(),
                    i.PercentComplete, i.TotalFloat, i.IsCritical ? "tak" : "nie"
                }.Select(Cell)).Append("\r\n");
        return File([.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(csv.ToString())], "text/csv", $"{g.Project.Code}-zadania.csv");
    }

    private async Task<List<ProjectMember>> MembersAsync(Guid id) =>
        [.. (await Db.Members.Include(m => m.User).Where(m => m.ProjectId == id).ToListAsync()).OrderBy(m => m.Role).ThenBy(m => m.User.DisplayName)];
}
