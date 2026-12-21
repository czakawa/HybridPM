using HybridPM.Planning;
using Microsoft.EntityFrameworkCore;

namespace HybridPM.Core;

public enum ProjectTemplate { Hybrid, Waterfall, Scrum, Empty }

public sealed record ProjectData(string Code, string Name, string? Description, DateOnly StartDate, DateOnly? Deadline,
    DateOnly? StatusDate, Priority Priority, decimal? Budget);

public sealed record PhaseData(string Name, PhaseMode Mode, double PlannedEffort, int SprintLengthDays, double InitialVelocity,
    int VelocityWindow, bool HasGate, bool GateIsBlocking, string? Criteria);

public class ProjectService(AppDbContext db, AccessService access, PlanningService planning, AuditLog audit, ICurrentUser user)
{
    // ---------- Projekt ----------

    public async Task<Guid> CreateAsync(ProjectData data, ProjectTemplate template)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        var project = new Project { Status = ProjectStatus.Active };
        await ApplyAsync(project, data);
        db.Projects.Add(project);
        db.Members.Add(new ProjectMember { ProjectId = project.Id, UserId = user.Id, Role = ProjectRole.Manager });
        BoardColumn Column(int position, string name, ColumnCategory category) =>
            new() { ProjectId = project.Id, Position = position, Name = name, Category = category };
        var todo = Column(0, "Do zrobienia", ColumnCategory.Todo);
        db.Columns.AddRange(todo, Column(1, "W toku", ColumnCategory.Doing), Column(2, "Przegląd", ColumnCategory.Doing), Column(3, "Gotowe", ColumnCategory.Done));
        new TemplateBuilder(db, project, todo).Build(template);
        audit.Add(project.Id, null, $"Utworzono projekt {project.Code}");
        await planning.RecalculateAsync(project.Id);
        await tx.CommitAsync();
        return project.Id;
    }

    public async Task UpdateAsync(Guid id, ProjectData data)
    {
        var project = await access.RequireEditableAsync(id, AccessService.Managers);
        await using var tx = await db.Database.BeginTransactionAsync();
        await ApplyAsync(project, data);
        audit.Add(id, null, "Zmieniono dane projektu");
        await planning.RecalculateAsync(id);
        await tx.CommitAsync();
    }

    private async Task ApplyAsync(Project p, ProjectData d)
    {
        var code = d.Code.Trim().ToUpperInvariant();
        if (await db.Projects.AnyAsync(x => x.Code == code && x.Id != p.Id)) throw new DomainException($"Kod {code} jest już zajęty.");
        if (d.Deadline < d.StartDate) throw new DomainException("Termin końcowy nie może być wcześniejszy niż początek projektu.");
        (p.Code, p.Name, p.Description) = (code, d.Name.Trim(), d.Description?.Trim());
        (p.StartDate, p.Deadline, p.StatusDate) = (Limits.Date(d.StartDate)!.Value, Limits.Date(d.Deadline), Limits.Date(d.StatusDate));
        (p.Priority, p.Budget) = (d.Priority, d.Budget);
    }

    public async Task SetStatusAsync(Guid id, ProjectStatus status)
    {
        await access.RequireAsync(id, AccessService.Managers);
        await using var tx = await db.Database.BeginTransactionAsync();
        var project = await db.Projects.FirstAsync(p => p.Id == id);
        project.Status = status;
        audit.Add(id, null, $"Zmieniono status projektu na „{Names.Of(status)}”");
        if (status is ProjectStatus.Active or ProjectStatus.Planned) await planning.RecalculateAsync(id);
        else await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    // ---------- Zespół ----------

    public async Task SetMemberAsync(Guid projectId, Guid userId, ProjectRole role)
    {
        await access.RequireEditableAsync(projectId, AccessService.Managers);
        var person = await db.Users.FirstOrDefaultAsync(u => u.Id == userId && u.IsActive) ?? throw new NotFoundException("Nie znaleziono osoby.");
        var members = await db.Members.Where(m => m.ProjectId == projectId).ToListAsync();
        var member = members.FirstOrDefault(m => m.UserId == userId);
        if (member is null) db.Members.Add(new ProjectMember { ProjectId = projectId, UserId = userId, Role = role });
        else
        {
            EnsureManagerRemains(members, member, role);
            member.Role = role;
        }
        audit.Add(projectId, null, $"{person.DisplayName}: rola „{Names.Of(role)}”");
        await db.SaveChangesAsync();
    }

    public async Task RemoveMemberAsync(Guid projectId, Guid userId)
    {
        await access.RequireEditableAsync(projectId, AccessService.Managers);
        var members = await db.Members.Include(m => m.User).Where(m => m.ProjectId == projectId).ToListAsync();
        var member = members.FirstOrDefault(m => m.UserId == userId) ?? throw new NotFoundException();
        EnsureManagerRemains(members, member, null);
        db.Members.Remove(member);
        // Bez dostępu do projektu nie może zostać ani praca do wykonania, ani powiadomienia z jego treścią.
        db.Assignments.RemoveRange(await db.Assignments.Where(a => a.UserId == userId && a.WorkItem.ProjectId == projectId && a.WorkItem.ActualFinish == null).ToListAsync());
        db.Allocations.RemoveRange(await db.Allocations.Where(a => a.UserId == userId && a.Phase.ProjectId == projectId).ToListAsync());
        db.Notifications.RemoveRange(await db.Notifications.Where(n => n.UserId == userId && n.ProjectId == projectId).ToListAsync());
        foreach (var risk in await db.Risks.Where(r => r.ProjectId == projectId && r.OwnerId == userId).ToListAsync()) risk.OwnerId = null;
        audit.Add(projectId, null, $"Usunięto z zespołu: {member.User.DisplayName}");
        await db.SaveChangesAsync();
    }

    private static void EnsureManagerRemains(List<ProjectMember> members, ProjectMember changed, ProjectRole? newRole)
    {
        if (changed.Role == ProjectRole.Manager && newRole != ProjectRole.Manager && members.Count(m => m.Role == ProjectRole.Manager) == 1)
            throw new DomainException("Projekt musi mieć co najmniej jednego kierownika.");
    }

    // ---------- Fazy i bramki ----------

    public async Task AddPhaseAsync(Guid projectId, PhaseData data)
    {
        await access.RequireEditableAsync(projectId, AccessService.Managers);
        await using var tx = await db.Database.BeginTransactionAsync();
        var g = await ProjectGraph.LoadAsync(db, projectId);
        var phase = new Phase { ProjectId = projectId, Position = g.Phases.Count };
        Apply(phase, data);
        db.Phases.Add(phase);
        ApplyGate(phase, null, data);
        if (phase.Mode == PhaseMode.Agile) AddBlock(g.Project, phase, g.Columns.First(c => c.Category == ColumnCategory.Todo));
        audit.Add(projectId, phase.Id, $"Dodano fazę „{phase.Name}” ({Names.Of(phase.Mode)})");
        await planning.RecalculateAsync(projectId);
        await tx.CommitAsync();
    }

    public async Task UpdatePhaseAsync(Guid phaseId, PhaseData data)
    {
        var phase = await FindPhaseAsync(phaseId);
        await access.RequireEditableAsync(phase.ProjectId, AccessService.Managers);
        await using var tx = await db.Database.BeginTransactionAsync();
        if (phase.Mode != data.Mode)
        {
            if (phase.Status != PhaseStatus.Planned) throw new DomainException("Tryb fazy można zmienić tylko przed jej rozpoczęciem.");
            var items = await db.WorkItems.Where(w => w.PhaseId == phaseId).ToListAsync();
            if (items.Any(i => i.Type != WorkItemType.AgileBlock))
                throw new DomainException("Przed zmianą trybu usuń lub przenieś zadania tej fazy.");
            var ids = items.Select(i => i.Id).ToList();
            db.Dependencies.RemoveRange(await db.Dependencies.Where(d => ids.Contains(d.PredecessorId) || ids.Contains(d.SuccessorId)).ToListAsync());
            db.WorkItems.RemoveRange(items);
            if (data.Mode == PhaseMode.Agile)
            {
                var project = await db.Projects.FirstAsync(p => p.Id == phase.ProjectId);
                AddBlock(project, phase, await db.Columns.Where(c => c.ProjectId == project.Id && c.Category == ColumnCategory.Todo).OrderBy(c => c.Position).FirstAsync());
            }
        }
        Apply(phase, data);
        ApplyGate(phase, phase.Gate, data);
        audit.Add(phase.ProjectId, phaseId, $"Zmieniono fazę „{phase.Name}”");
        await planning.RecalculateAsync(phase.ProjectId);
        await tx.CommitAsync();
    }

    public async Task DeletePhaseAsync(Guid phaseId)
    {
        var phase = await FindPhaseAsync(phaseId);
        await access.RequireEditableAsync(phase.ProjectId, AccessService.Managers);
        if (phase.Status != PhaseStatus.Planned) throw new DomainException("Można usunąć tylko fazę, która się nie rozpoczęła.");
        await using var tx = await db.Database.BeginTransactionAsync();
        var items = await db.WorkItems.Where(w => w.PhaseId == phaseId).ToListAsync();
        if (items.Any(i => i.Type != WorkItemType.AgileBlock)) throw new DomainException("Faza zawiera zadania. Najpierw je usuń.");
        var ids = items.Select(i => i.Id).ToList();
        db.Dependencies.RemoveRange(await db.Dependencies.Where(d => ids.Contains(d.PredecessorId) || ids.Contains(d.SuccessorId)).ToListAsync());
        db.BaselineItems.RemoveRange(await db.BaselineItems.Where(b => ids.Contains(b.WorkItemId)).ToListAsync());
        db.WorkItems.RemoveRange(items);
        db.Phases.Remove(phase);
        await db.SaveChangesAsync();
        var rest = await db.Phases.Where(p => p.ProjectId == phase.ProjectId).OrderBy(p => p.Position).ToListAsync();
        for (var i = 0; i < rest.Count; i++) rest[i].Position = i;
        audit.Add(phase.ProjectId, phaseId, $"Usunięto fazę „{phase.Name}”");
        await planning.RecalculateAsync(phase.ProjectId);
        await tx.CommitAsync();
    }

    public async Task StartPhaseAsync(Guid phaseId)
    {
        var phase = await FindPhaseAsync(phaseId);
        await access.RequireEditableAsync(phase.ProjectId, AccessService.Managers);
        if (phase.Status != PhaseStatus.Planned) throw new DomainException("Ta faza już się rozpoczęła.");
        var earlier = await db.Phases.Include(p => p.Gate).Where(p => p.ProjectId == phase.ProjectId && p.Position < phase.Position).OrderBy(p => p.Position).ToListAsync();
        var blocking = earlier.FirstOrDefault(p => p.Gate is { IsBlocking: true, IsPassed: false });
        if (blocking is not null)
            throw new DomainException($"Nie można zacząć fazy „{phase.Name}”, dopóki bramka fazy „{blocking.Name}” nie ma pozytywnej decyzji.");
        phase.Status = PhaseStatus.Active;
        audit.Add(phase.ProjectId, phaseId, $"Rozpoczęto fazę „{phase.Name}”");
        await db.SaveChangesAsync();
    }

    /// <summary>Zgłasza fazę do odbioru, a fazę bez bramki od razu kończy.</summary>
    public async Task FinishPhaseAsync(Guid phaseId)
    {
        var phase = await FindPhaseAsync(phaseId);
        await access.RequireEditableAsync(phase.ProjectId, AccessService.Managers);
        if (phase.Status != PhaseStatus.Active) throw new DomainException("Zakończyć można tylko trwającą fazę.");
        if (phase.Sprints.Any(s => s.Status == SprintStatus.Active)) throw new DomainException("Najpierw zamknij trwający sprint.");
        await using var tx = await db.Database.BeginTransactionAsync();
        if (phase.Gate is null)
        {
            await EnsureAllDoneAsync(phase);
            await CompleteAsync(phase);
        }
        else
        {
            phase.Status = PhaseStatus.Review;
            phase.Gate.Decision = GateDecision.Pending;
            audit.Add(phase.ProjectId, phaseId, $"Zgłoszono fazę „{phase.Name}” do odbioru");
        }
        await planning.RecalculateAsync(phase.ProjectId);
        await tx.CommitAsync();
    }

    public async Task DecideAsync(Guid phaseId, GateDecision decision, string? justification, Guid[] metCriteria)
    {
        var phase = await FindPhaseAsync(phaseId);
        await access.RequireEditableAsync(phase.ProjectId, AccessService.Managers);
        if (phase.Gate is null || phase.Status != PhaseStatus.Review) throw new DomainException("Ta faza nie czeka na decyzję.");
        if (decision == GateDecision.Pending) throw new DomainException("Wybierz decyzję.");
        var gate = phase.Gate;
        foreach (var c in gate.Criteria) c.IsMet = metCriteria.Contains(c.Id);
        justification = justification?.Trim();
        if (decision == GateDecision.Accepted && gate.Criteria.Any(c => !c.IsMet))
            throw new DomainException("Nie wszystkie kryteria są spełnione. Wybierz przyjęcie warunkowe z uzasadnieniem albo odrzuć fazę.");
        if (decision != GateDecision.Accepted && string.IsNullOrEmpty(justification))
            throw new DomainException("Ta decyzja wymaga uzasadnienia.");
        if (decision == GateDecision.Accepted) await EnsureAllDoneAsync(phase);

        await using var tx = await db.Database.BeginTransactionAsync();
        (gate.Decision, gate.Justification, gate.DecidedById, gate.DecidedAt) = (decision, justification, user.Id, DateTime.UtcNow);
        audit.Add(phase.ProjectId, phaseId, $"Bramka fazy „{phase.Name}”: {Names.Of(decision)}");
        if (decision == GateDecision.Rejected) phase.Status = PhaseStatus.Active;
        else await CompleteAsync(phase);
        await planning.RecalculateAsync(phase.ProjectId);
        await tx.CommitAsync();
    }

    private async Task EnsureAllDoneAsync(Phase phase)
    {
        var g = await ProjectGraph.LoadAsync(db, phase.ProjectId);
        var open = phase.Mode == PhaseMode.Agile
            ? g.Backlog(phase.Id).Count(i => !g.IsDone(i))
            : g.Leaves(phase.Id).Count(i => i.Type == WorkItemType.Task && !g.IsDone(i));
        if (open > 0) throw new DomainException($"Faza ma niezakończone elementy: {open}. Dokończ je albo wybierz przyjęcie warunkowe.");
    }

    private async Task CompleteAsync(Phase phase)
    {
        phase.Status = PhaseStatus.Completed;
        // Kamienie milowe fazy są osiągnięte z chwilą odbioru.
        var project = await db.Projects.FirstAsync(p => p.Id == phase.ProjectId);
        var done = await db.Columns.Where(c => c.ProjectId == phase.ProjectId && c.Category == ColumnCategory.Done).OrderBy(c => c.Position).FirstAsync();
        var milestones = await db.WorkItems.Where(w => w.PhaseId == phase.Id && (w.Type == WorkItemType.Milestone || w.Type == WorkItemType.AgileBlock)).ToListAsync();
        foreach (var m in milestones.Where(m => m.ActualFinish is null))
        {
            m.ColumnId = done.Id;
            m.PercentComplete = 100;
            if (m.Type == WorkItemType.Milestone) m.ActualStart = m.ActualFinish = project.Today;
            m.Version++;
        }
        audit.Add(phase.ProjectId, phase.Id, $"Zakończono fazę „{phase.Name}”");
    }

    private async Task<Phase> FindPhaseAsync(Guid id)
    {
        var phase = await db.Phases.Include(p => p.Sprints).Include(p => p.Gate).ThenInclude(x => x!.Criteria).FirstOrDefaultAsync(p => p.Id == id)
            ?? throw new NotFoundException("Nie znaleziono fazy.");
        await access.RequireAsync(phase.ProjectId, AccessService.Everyone);
        return phase;
    }

    private static void Apply(Phase p, PhaseData d)
    {
        (p.Name, p.Mode, p.PlannedEffort) = (d.Name.Trim(), d.Mode, d.PlannedEffort);
        (p.SprintLengthDays, p.InitialVelocity, p.VelocityWindow) = (d.SprintLengthDays, d.InitialVelocity, d.VelocityWindow);
    }

    private void ApplyGate(Phase phase, Gate? gate, PhaseData d)
    {
        if (!d.HasGate)
        {
            if (gate is null) return;
            if (phase.Status is PhaseStatus.Review or PhaseStatus.Completed) throw new DomainException("Nie można usunąć bramki fazy, która jest w odbiorze lub zakończona.");
            db.Gates.Remove(gate);
            return;
        }
        if (gate is null)
        {
            gate = new Gate { PhaseId = phase.Id };
            db.Gates.Add(gate);
        }
        gate.IsBlocking = d.GateIsBlocking;
        var texts = (d.Criteria ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().ToList();
        var old = gate.Criteria.ToList();
        foreach (var c in old.Where(c => !texts.Contains(c.Text))) db.GateCriteria.Remove(c);
        for (var i = 0; i < texts.Count; i++)
        {
            var existing = old.FirstOrDefault(c => c.Text == texts[i]);
            if (existing is null) db.GateCriteria.Add(new GateCriterion { GateId = gate.Id, Position = i, Text = texts[i] });
            else existing.Position = i;
        }
    }

    private void AddBlock(Project project, Phase phase, BoardColumn todo) => db.WorkItems.Add(new WorkItem
    {
        ProjectId = project.Id, PhaseId = phase.Id, ColumnId = todo.Id, Number = project.NextItemNumber++,
        Type = WorkItemType.AgileBlock, Title = "Sprinty", DurationDays = 4 * phase.SprintLengthDays
    });
}

/// <summary>Buduje startową zawartość projektu z szablonu.</summary>
internal class TemplateBuilder(AppDbContext db, Project project, BoardColumn todo)
{
    private int _phase;
    private Guid? _last;

    public void Build(ProjectTemplate template)
    {
        switch (template)
        {
            case ProjectTemplate.Waterfall:
                Waterfall("Analiza", 80, ["Specyfikacja wymagań zatwierdzona"], ("Zebranie wymagań", 5, 40), ("Specyfikacja wymagań", 5, 40));
                Waterfall("Projekt", 80, ["Projekt techniczny zatwierdzony"], ("Projekt architektury", 5, 40), ("Projekt interfejsu i bazy", 5, 40));
                Waterfall("Implementacja", 320, ["Wszystkie moduły zintegrowane"], ("Implementacja modułów", 30, 240), ("Integracja", 10, 80));
                Waterfall("Testy", 120, ["Brak błędów blokujących"], ("Testy systemowe", 10, 80), ("Testy akceptacyjne", 5, 40));
                Waterfall("Wdrożenie", 40, ["Protokół odbioru podpisany"], ("Instalacja i szkolenie", 5, 40));
                break;
            case ProjectTemplate.Scrum:
                Agile("Wytwarzanie", 600, ["Cel produktu osiągnięty"]);
                break;
            case ProjectTemplate.Hybrid:
                Waterfall("Analiza i projekt", 160, ["Wymagania zatwierdzone", "Architektura zatwierdzona"], ("Analiza wymagań", 10, 80), ("Projekt architektury", 8, 80));
                Agile("Implementacja", 640, ["Wszystkie historyjki odebrane przez właściciela produktu"]);
                Waterfall("Testy i wdrożenie", 160, ["Testy akceptacyjne zaliczone", "Protokół odbioru podpisany"], ("Testy akceptacyjne", 10, 120), ("Wdrożenie", 3, 40));
                break;
        }
    }

    private Phase AddPhase(string name, PhaseMode mode, double effort, string[] criteria)
    {
        var phase = new Phase { ProjectId = project.Id, Position = _phase++, Name = name, Mode = mode, PlannedEffort = effort };
        var gate = new Gate { PhaseId = phase.Id };
        db.Phases.Add(phase);
        db.Gates.Add(gate);
        for (var i = 0; i < criteria.Length; i++) db.GateCriteria.Add(new GateCriterion { GateId = gate.Id, Position = i, Text = criteria[i] });
        return phase;
    }

    private void Waterfall(string name, double effort, string[] criteria, params (string Title, int Days, double Hours)[] tasks)
    {
        var phase = AddPhase(name, PhaseMode.Waterfall, effort, criteria);
        var position = 0;
        foreach (var (title, days, hours) in tasks) Add(phase, WorkItemType.Task, title, days, hours, position++);
        Add(phase, WorkItemType.Milestone, $"Odbiór: {name}", 0, 0, position);
    }

    private void Agile(string name, double effort, string[] criteria)
    {
        var phase = AddPhase(name, PhaseMode.Agile, effort, criteria);
        Add(phase, WorkItemType.AgileBlock, "Sprinty", 4 * phase.SprintLengthDays, 0, 0);
    }

    private void Add(Phase phase, WorkItemType type, string title, int days, double hours, int position)
    {
        var item = new WorkItem
        {
            ProjectId = project.Id, PhaseId = phase.Id, ColumnId = todo.Id, Number = project.NextItemNumber++,
            Type = type, Title = title, DurationDays = days, EstimateHours = hours, Position = position, BoardPosition = position
        };
        db.WorkItems.Add(item);
        if (_last is { } previous) db.Dependencies.Add(new Dependency { ProjectId = project.Id, PredecessorId = previous, SuccessorId = item.Id });
        _last = item.Id;
    }
}
