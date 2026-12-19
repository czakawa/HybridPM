using Microsoft.EntityFrameworkCore;

namespace HybridPM.Core;

public sealed record CardData(string Title, string? Description, Priority Priority, DateOnly? DueDate, int? StoryPoints,
    double EstimateHours, Guid? ParentId, string? Labels, int Version);

/// <summary>Zmiana wiersza tabeli harmonogramu; null oznacza pole bez zmian.</summary>
public sealed record ScheduleChange(string? Title = null, int? Duration = null, DateOnly? Start = null, bool ClearConstraint = false,
    int? Percent = null, double? Hours = null, string? Predecessors = null, int? Version = null, DateOnly? Finish = null);

public class WorkItemService(AppDbContext db, AccessService access, PlanningService planning, AuditLog audit, ICurrentUser user, NotificationService notifications, FileStorage storage)
{
    public async Task<WorkItem> CreateAsync(Guid phaseId, WorkItemType type, string title, Guid? parentId = null, Guid? columnId = null, Guid? sprintId = null, int? points = null)
    {
        var phase = await db.Phases.FirstOrDefaultAsync(p => p.Id == phaseId) ?? throw new NotFoundException("Nie znaleziono fazy.");
        var waterfall = type is WorkItemType.Task or WorkItemType.Milestone;
        var project = await access.RequireEditableAsync(phase.ProjectId, waterfall ? AccessService.Managers : AccessService.BacklogOwners);
        if (string.IsNullOrWhiteSpace(title)) throw new DomainException("Podaj tytuł.");
        if (phase.Status == PhaseStatus.Completed) throw new DomainException("Faza jest zakończona, nie można dodać do niej pracy.");
        if (type == WorkItemType.AgileBlock || waterfall != (phase.Mode == PhaseMode.Waterfall))
            throw new DomainException($"Element typu „{Names.Of(type)}” nie pasuje do fazy: {Names.Of(phase.Mode).ToLower()}.");

        await using var tx = await db.Database.BeginTransactionAsync();
        var g = await ProjectGraph.LoadAsync(db, project.Id);
        var column = columnId is { } cid ? g.Columns.FirstOrDefault(c => c.Id == cid) ?? throw new NotFoundException()
            : g.Columns.First(c => c.Category == ColumnCategory.Todo);
        if (parentId is { } pid) ValidateParent(g, null, type, phaseId, pid);
        if (sprintId is { } sid && !g.Phases.First(p => p.Id == phaseId).Sprints.Any(s => s.Id == sid && s.Status != SprintStatus.Closed))
            throw new DomainException("Nie można dodać elementu do tego sprintu.");
        if (column.Category != ColumnCategory.Todo) EnsurePhaseActive(phase);
        EnsureWipLimit(g, column, phaseId, null);

        var item = new WorkItem
        {
            ProjectId = project.Id, PhaseId = phaseId, ColumnId = column.Id, ParentId = parentId, SprintId = sprintId,
            Number = project.NextItemNumber++, Type = type, Title = title.Trim(), DurationDays = type == WorkItemType.Milestone ? 0 : 1,
            StoryPoints = type is WorkItemType.Story or WorkItemType.Bug ? Limits.Points(points) : null,
            Position = g.Items.Where(i => i.PhaseId == phaseId).Select(i => i.Position).DefaultIfEmpty(-1).Max() + 1,
            BoardPosition = g.Items.Where(i => i.ColumnId == column.Id).Select(i => i.BoardPosition).DefaultIfEmpty(-1).Max() + 1
        };
        ApplyColumn(item, column, project.Today);
        db.WorkItems.Add(item);
        audit.Add(project.Id, item.Id, $"Dodano #{item.Number} {item.Title}");
        await planning.RecalculateAsync(project.Id);
        await tx.CommitAsync();
        return item;
    }

    // ---------- Okno karty ----------

    public async Task<WorkItem> GetAsync(Guid id)
    {
        var item = await db.WorkItems.Include(w => w.Project).Include(w => w.Phase).Include(w => w.Column).Include(w => w.Sprint)
            .Include(w => w.Checklist).Include(w => w.Comments).ThenInclude(c => c.Author)
            .Include(w => w.Assignments).ThenInclude(a => a.User).Include(w => w.Labels).ThenInclude(l => l.Label)
            .FirstOrDefaultAsync(w => w.Id == id) ?? throw new NotFoundException();
        await access.RequireAsync(item.ProjectId, AccessService.Everyone);
        return item;
    }

    public async Task UpdateAsync(Guid id, CardData data)
    {
        var item = await FindAsync(id, AccessService.Contributors);
        EnsureVersion(item, data.Version);
        var role = await access.RoleAsync(item.ProjectId);
        if (string.IsNullOrWhiteSpace(data.Title)) throw new DomainException("Podaj tytuł.");
        if (item.IsBacklogItem && data.StoryPoints != item.StoryPoints && role is not (ProjectRole.Manager or ProjectRole.ProductOwner))
            throw new ForbiddenException("Punkty zmienia kierownik projektu lub właściciel produktu.");
        if (item.IsWaterfall && data.EstimateHours != item.EstimateHours && role != ProjectRole.Manager)
            throw new ForbiddenException("Pracochłonność zmienia kierownik projektu.");

        await using var tx = await db.Database.BeginTransactionAsync();
        var g = await ProjectGraph.LoadAsync(db, item.ProjectId);
        if (item.Type != WorkItemType.AgileBlock && !item.IsWaterfall && data.ParentId != item.ParentId)
        {
            if (data.ParentId is { } parent) ValidateParent(g, item, item.Type, item.PhaseId, parent);
            item.ParentId = data.ParentId;
        }
        (item.Title, item.Description, item.Priority, item.DueDate) = (data.Title.Trim(), data.Description?.Trim(), data.Priority, Limits.Date(data.DueDate));
        if (item.IsBacklogItem) item.StoryPoints = Limits.Points(data.StoryPoints);
        if (item.Type == WorkItemType.Task && !g.IsSummary(item)) item.EstimateHours = Limits.Hours(data.EstimateHours);
        await SetLabelsAsync(item, data.Labels);
        item.Version++;
        audit.Add(item.ProjectId, item.Id, $"Zmieniono kartę #{item.Number}");
        await planning.RecalculateAsync(item.ProjectId);
        await tx.CommitAsync();
    }

    private async Task SetLabelsAsync(WorkItem item, string? text)
    {
        var names = (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(n => n.Length > 40 ? n[..40] : n).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
        if (names.Count > Limits.MaxLabels) throw new DomainException($"Karta może mieć najwyżej {Limits.MaxLabels} etykiet.");
        var current = await db.WorkItemLabels.Include(l => l.Label).Where(l => l.WorkItemId == item.Id).ToListAsync();
        var all = await db.Labels.Where(l => l.ProjectId == item.ProjectId).ToListAsync();
        bool Same(string a, string b) => string.Equals(a, b, StringComparison.CurrentCultureIgnoreCase);
        foreach (var old in current.Where(c => !names.Any(n => Same(n, c.Label.Name)))) db.WorkItemLabels.Remove(old);
        foreach (var name in names.Where(n => !current.Any(c => Same(n, c.Label.Name))))
        {
            var label = all.FirstOrDefault(l => Same(l.Name, name));
            if (label is null) db.Labels.Add(label = new Label { ProjectId = item.ProjectId, Name = name });
            db.WorkItemLabels.Add(new WorkItemLabel { WorkItemId = item.Id, LabelId = label.Id });
        }
    }

    public async Task CommentAsync(Guid id, string text)
    {
        var item = await FindAsync(id, AccessService.Contributors);
        if (string.IsNullOrWhiteSpace(text)) throw new DomainException("Komentarz jest pusty.");
        db.Comments.Add(new Comment { WorkItemId = id, AuthorId = user.Id, Text = text.Trim() });
        audit.Add(item.ProjectId, id, $"Skomentowano #{item.Number}");
        var members = await db.Members.Where(m => m.ProjectId == item.ProjectId).Select(m => m.UserId).ToListAsync();
        foreach (var person in await db.Assignments.Where(a => a.WorkItemId == id && members.Contains(a.UserId)).Select(a => a.UserId).ToListAsync())
            notifications.Add(person, item.ProjectId, id, NotificationKind.Commented, $"{user.Name} komentuje #{item.Number} {item.Title}");
        await db.SaveChangesAsync();
    }

    public async Task AddChecklistItemAsync(Guid id, string text)
    {
        await FindAsync(id, AccessService.Contributors);
        if (string.IsNullOrWhiteSpace(text)) throw new DomainException("Wpisz treść punktu.");
        var count = await db.ChecklistItems.CountAsync(c => c.WorkItemId == id);
        db.ChecklistItems.Add(new ChecklistItem { WorkItemId = id, Position = count, Text = text.Trim() });
        await db.SaveChangesAsync();
    }

    public async Task ToggleChecklistItemAsync(Guid checklistItemId)
    {
        var entry = await db.ChecklistItems.FirstOrDefaultAsync(c => c.Id == checklistItemId) ?? throw new NotFoundException();
        await FindAsync(entry.WorkItemId, AccessService.Contributors);
        entry.IsDone = !entry.IsDone;
        await db.SaveChangesAsync();
    }

    public async Task DeleteChecklistItemAsync(Guid checklistItemId)
    {
        var entry = await db.ChecklistItems.FirstOrDefaultAsync(c => c.Id == checklistItemId) ?? throw new NotFoundException();
        await FindAsync(entry.WorkItemId, AccessService.Contributors);
        db.ChecklistItems.Remove(entry);
        await db.SaveChangesAsync();
    }

    public async Task AssignAsync(Guid id, Guid userId, double hours)
    {
        var item = await FindAsync(id, AccessService.Contributors);
        Limits.Hours(hours);
        if (!await db.Members.AnyAsync(m => m.ProjectId == item.ProjectId && m.UserId == userId && m.Role != ProjectRole.Viewer))
            throw new DomainException("Zadanie można przydzielić tylko osobie z zespołu projektu, która nie jest obserwatorem.");
        var existing = await db.Assignments.FirstOrDefaultAsync(a => a.WorkItemId == id && a.UserId == userId);
        if (existing is null)
        {
            db.Assignments.Add(new Assignment { WorkItemId = id, UserId = userId, Hours = item.IsWaterfall ? hours : 0 });
            notifications.Add(userId, item.ProjectId, id, NotificationKind.Assigned, $"{user.Name} przydziela Ci #{item.Number} {item.Title}");
        }
        else existing.Hours = item.IsWaterfall ? hours : 0;
        audit.Add(item.ProjectId, id, $"Zmieniono przydział osób w #{item.Number}");
        await db.SaveChangesAsync();
    }

    public async Task UnassignAsync(Guid id, Guid userId)
    {
        var item = await FindAsync(id, AccessService.Contributors);
        var existing = await db.Assignments.FirstOrDefaultAsync(a => a.WorkItemId == id && a.UserId == userId) ?? throw new NotFoundException();
        db.Assignments.Remove(existing);
        audit.Add(item.ProjectId, id, $"Usunięto osobę z #{item.Number}");
        await db.SaveChangesAsync();
    }

    // ---------- Powiązania ----------

    /// <summary>Łączy element z innym o podanym numerze, także z innej fazy, np. historyjkę z wymaganiem.</summary>
    public async Task LinkAsync(Guid id, int number, ItemLinkKind kind)
    {
        var item = await FindAsync(id, AccessService.Contributors);
        var target = await db.WorkItems.FirstOrDefaultAsync(w => w.ProjectId == item.ProjectId && w.Number == number)
            ?? throw new DomainException($"W projekcie nie ma elementu o numerze {number}.");
        if (target.Id == id) throw new DomainException("Elementu nie można powiązać z nim samym.");
        if (await db.ItemLinks.AnyAsync(l => (l.SourceId == id && l.TargetId == target.Id) || (l.SourceId == target.Id && l.TargetId == id)))
            throw new DomainException($"Elementy #{item.Number} i #{number} są już powiązane.");
        db.ItemLinks.Add(new WorkItemLink { SourceId = id, TargetId = target.Id, Kind = Limits.Defined(kind) });
        audit.Add(item.ProjectId, id, $"#{item.Number}: {Names.Of(kind).ToLower()} #{number} {target.Title}");
        await db.SaveChangesAsync();
    }

    public async Task UnlinkAsync(Guid linkId)
    {
        var link = await db.ItemLinks.FirstOrDefaultAsync(l => l.Id == linkId) ?? throw new NotFoundException();
        var item = await FindAsync(link.SourceId, AccessService.Contributors);
        db.ItemLinks.Remove(link);
        audit.Add(item.ProjectId, item.Id, $"Usunięto powiązanie z #{item.Number}");
        await db.SaveChangesAsync();
    }

    // ---------- Tablica ----------

    public async Task MoveAsync(Guid id, Guid columnId, int index, int version)
    {
        var item = await FindAsync(id, AccessService.Contributors);
        EnsureVersion(item, version);
        await using var tx = await db.Database.BeginTransactionAsync();
        var g = await ProjectGraph.LoadAsync(db, item.ProjectId);
        var column = g.Columns.FirstOrDefault(c => c.Id == columnId) ?? throw new NotFoundException();
        if (item.Type is WorkItemType.AgileBlock or WorkItemType.Epic || g.IsSummary(item)) throw new DomainException("Stan tego elementu wynika z jego części.");
        if (column.Id != item.ColumnId)
        {
            var phase = g.Phases.First(p => p.Id == item.PhaseId);
            EnsurePhaseActive(phase);
            EnsureWipLimit(g, column, item.PhaseId, item.Id);
            ChangeColumn(g, item, column);
        }
        var cards = g.Items.Where(i => i.ColumnId == columnId && i.Id != id && i.PhaseId == item.PhaseId).OrderBy(i => i.BoardPosition).ToList();
        cards.Insert(Math.Clamp(index, 0, cards.Count), item);
        for (var i = 0; i < cards.Count; i++) cards[i].BoardPosition = i;
        item.Version++;
        await planning.RecalculateAsync(item.ProjectId);
        await tx.CommitAsync();
    }

    private void ChangeColumn(ProjectGraph g, WorkItem item, BoardColumn column)
    {
        var from = g.Columns.First(c => c.Id == item.ColumnId);
        db.Transitions.Add(new ItemTransition { WorkItemId = item.Id, FromColumnId = from.Id, ToColumnId = column.Id, ActorId = user.Id });
        audit.Add(item.ProjectId, item.Id, $"#{item.Number} {item.Title}: „{from.Name}” → „{column.Name}”");
        item.ColumnId = column.Id;
        ApplyColumn(item, column, g.Project.Today);
    }

    /// <summary>Zasady zgodności tablicy z Ganttem (docs/02, punkt 2.5).</summary>
    private static void ApplyColumn(WorkItem item, BoardColumn column, DateOnly today)
    {
        switch (column.Category)
        {
            case ColumnCategory.Todo:
                item.ActualStart = item.ActualFinish = null;
                item.PercentComplete = 0;
                break;
            case ColumnCategory.Doing:
                item.ActualStart ??= today;
                item.ActualFinish = null;
                if (item.PercentComplete == 100) item.PercentComplete = 90; // cofnięte z „Gotowe”: do ponownego podania
                break;
            case ColumnCategory.Done:
                item.ActualStart ??= today;
                item.ActualFinish ??= today;
                item.PercentComplete = 100;
                break;
        }
    }

    // ---------- Tabela harmonogramu ----------

    public async Task UpdateScheduleAsync(Guid id, ScheduleChange change)
    {
        var item = await FindAsync(id, AccessService.Managers);
        if (change.Version is { } version) EnsureVersion(item, version);
        await using var tx = await db.Database.BeginTransactionAsync();
        var g = await ProjectGraph.LoadAsync(db, item.ProjectId);
        var summary = g.IsSummary(item);
        var block = item.Type == WorkItemType.AgileBlock;

        Limits.Date(change.Start);
        Limits.Date(change.Finish);
        if (change.Title is { } title)
            item.Title = string.IsNullOrWhiteSpace(title) ? throw new DomainException("Podaj nazwę zadania.") : title.Trim();
        // Przeciągnięcie końca paska podaje datę, z której wynika czas w dniach roboczych.
        var newDuration = change.Finish is { } finish && item.PlannedStart is { } from ? Math.Max(1, g.Calendar.CountWorkdays(from, finish)) : change.Duration;
        if (newDuration is { } duration && duration != item.DurationDays)
        {
            if (block) throw new DomainException("Czas fazy zwinnej wynika z backlogu i prędkości zespołu. Zmień punkty lub parametry fazy.");
            if (summary) throw new DomainException("Czas zadania zbiorczego wynika z podzadań.");
            if (item.Type == WorkItemType.Milestone) throw new DomainException("Kamień milowy ma czas 0.");
            item.DurationDays = duration is < 1 or > 2000 ? throw new DomainException("Czas musi wynosić od 1 do 2000 dni.") : duration;
        }
        if (change.Hours is { } hours && !summary && item.Type == WorkItemType.Task)
            item.EstimateHours = Limits.Hours(hours);
        if (change.ClearConstraint) item.ConstraintDate = null;
        else if (change.Start is { } start && start != item.PlannedStart)
        {
            if (block) throw new DomainException("Początek fazy zwinnej wynika z poprzedników i dat sprintów.");
            if (summary) throw new DomainException("Daty zadania zbiorczego wynikają z podzadań.");
            if (item.ActualStart is not null) throw new DomainException("Zadanie już się rozpoczęło, jego początku nie można przesunąć.");
            if (start < g.Project.StartDate) throw new DomainException("Zadanie nie może zacząć się przed początkiem projektu.");
            item.ConstraintDate = start;
        }
        if (change.Percent is { } percent && percent != item.PercentComplete)
        {
            if (block || summary) throw new DomainException("Postęp tego wiersza jest wyliczany.");
            if (item.Type == WorkItemType.Milestone && percent is not (0 or 100)) throw new DomainException("Kamień milowy ma postęp 0 albo 100.");
            SetPercent(g, item, Math.Clamp(percent, 0, 100));
        }
        if (change.Predecessors is not null) await planning.SetPredecessorsAsync(g, item, change.Predecessors);
        item.Version++;
        audit.Add(item.ProjectId, item.Id, $"Zmieniono harmonogram #{item.Number} {item.Title}");
        await planning.RecalculateAsync(item.ProjectId);
        await tx.CommitAsync();
    }

    private void SetPercent(ProjectGraph g, WorkItem item, int percent)
    {
        EnsurePhaseActive(g.Phases.First(p => p.Id == item.PhaseId));
        var target = percent == 100 ? ColumnCategory.Done : percent > 0 ? ColumnCategory.Doing : ColumnCategory.Todo;
        var current = g.Columns.First(c => c.Id == item.ColumnId);
        if (current.Category != target) ChangeColumn(g, item, g.Columns.First(c => c.Category == target));
        item.PercentComplete = percent;
    }

    /// <summary>Zmienia poziom w hierarchii: zadanie staje się podzadaniem poprzedniego albo wychodzi poziom wyżej.</summary>
    public async Task IndentAsync(Guid id, bool deeper)
    {
        var item = await FindAsync(id, AccessService.Managers);
        if (!item.IsWaterfall) throw new DomainException("Hierarchia dotyczy zadań kaskadowych.");
        await using var tx = await db.Database.BeginTransactionAsync();
        var g = await ProjectGraph.LoadAsync(db, item.ProjectId);
        if (deeper)
        {
            var above = g.Items.Where(i => i.PhaseId == item.PhaseId && i.ParentId == item.ParentId && i.IsWaterfall && i.Position < item.Position)
                .OrderByDescending(i => i.Position).FirstOrDefault() ?? throw new DomainException("Nad zadaniem nie ma innego na tym samym poziomie.");
            ValidateParent(g, item, item.Type, item.PhaseId, above.Id);
            item.ParentId = above.Id;
        }
        else
        {
            var parent = g.Items.FirstOrDefault(i => i.Id == item.ParentId) ?? throw new DomainException("Zadanie jest już na najwyższym poziomie.");
            item.ParentId = parent.ParentId;
            foreach (var next in g.Items.Where(i => i.PhaseId == item.PhaseId && i.ParentId == parent.ParentId && i.Position > parent.Position && i.Id != item.Id)) next.Position++;
            item.Position = parent.Position + 1;
        }
        item.Version++;
        audit.Add(item.ProjectId, item.Id, $"Zmieniono poziom zadania #{item.Number}");
        await planning.RecalculateAsync(item.ProjectId);
        await tx.CommitAsync();
    }

    /// <summary>Przesuwa zadanie o jedno miejsce w górę lub w dół na jego poziomie.</summary>
    public async Task ReorderAsync(Guid id, int direction)
    {
        var item = await FindAsync(id, AccessService.Managers);
        var siblings = (await db.WorkItems.Where(i => i.PhaseId == item.PhaseId).ToListAsync())
            .Where(i => i.ParentId == item.ParentId && i.IsWaterfall).OrderBy(i => i.Position).ToList();
        var index = siblings.FindIndex(i => i.Id == id);
        var target = index + Math.Sign(direction);
        if (index < 0 || target < 0 || target >= siblings.Count) return;
        (siblings[index], siblings[target]) = (siblings[target], siblings[index]);
        for (var i = 0; i < siblings.Count; i++) siblings[i].Position = i;
        await planning.RecalculateAsync(item.ProjectId);
    }

    public async Task DeleteAsync(Guid id)
    {
        var item = await FindAsync(id, AccessService.Contributors);
        await access.RequireAsync(item.ProjectId, item.IsWaterfall ? AccessService.Managers : AccessService.BacklogOwners);
        if (item.Type == WorkItemType.AgileBlock) throw new DomainException("Blok zwinny usuwa się razem z fazą.");
        await using var tx = await db.Database.BeginTransactionAsync();
        if (await db.WorkItems.AnyAsync(w => w.ParentId == id)) throw new DomainException("Element ma części podrzędne. Najpierw je usuń lub przenieś.");
        db.Dependencies.RemoveRange(await db.Dependencies.Where(d => d.PredecessorId == id || d.SuccessorId == id).ToListAsync());
        db.BaselineItems.RemoveRange(await db.BaselineItems.Where(b => b.WorkItemId == id).ToListAsync());
        var files = await db.Attachments.Where(a => a.WorkItemId == id).Select(a => a.StoredName).ToListAsync();
        db.WorkItems.Remove(item);
        audit.Add(item.ProjectId, id, $"Usunięto #{item.Number} {item.Title}");
        await planning.RecalculateAsync(item.ProjectId);
        await tx.CommitAsync();
        foreach (var file in files) File.Delete(Path.Combine(storage.Root, file));
    }

    // ---------- Kolumny ----------

    public async Task SaveColumnAsync(Guid projectId, Guid? columnId, string name, ColumnCategory category, int? wipLimit)
    {
        await access.RequireEditableAsync(projectId, AccessService.Managers);
        if (string.IsNullOrWhiteSpace(name)) throw new DomainException("Podaj nazwę kolumny.");
        if (wipLimit is < 1) throw new DomainException("Limit musi wynosić co najmniej 1.");
        var columns = await db.Columns.Where(c => c.ProjectId == projectId).OrderBy(c => c.Position).ToListAsync();
        if (columnId is null)
        {
            // Nowa kolumna trafia za ostatnią kolumnę tej samej lub wcześniejszej kategorii.
            var position = columns.Count(c => c.Category <= category);
            foreach (var c in columns.Where(c => c.Position >= position)) c.Position++;
            db.Columns.Add(new BoardColumn { ProjectId = projectId, Name = name.Trim(), Category = category, WipLimit = wipLimit, Position = position });
        }
        else
        {
            var column = columns.FirstOrDefault(c => c.Id == columnId) ?? throw new NotFoundException();
            if (column.Category != category && await db.WorkItems.AnyAsync(w => w.ColumnId == column.Id))
                throw new DomainException("Kategorię można zmienić tylko w pustej kolumnie.");
            if (column.Category != category && columns.Count(c => c.Category == column.Category) == 1)
                throw new DomainException($"Tablica musi mieć kolumnę kategorii „{Names.Of(column.Category)}”.");
            (column.Name, column.Category, column.WipLimit) = (name.Trim(), category, wipLimit);
        }
        audit.Add(projectId, null, $"Zmieniono kolumny tablicy: „{name.Trim()}”");
        await db.SaveChangesAsync();
    }

    public async Task DeleteColumnAsync(Guid projectId, Guid columnId)
    {
        await access.RequireEditableAsync(projectId, AccessService.Managers);
        var columns = await db.Columns.Where(c => c.ProjectId == projectId).OrderBy(c => c.Position).ToListAsync();
        var column = columns.FirstOrDefault(c => c.Id == columnId) ?? throw new NotFoundException();
        if (await db.WorkItems.AnyAsync(w => w.ColumnId == columnId)) throw new DomainException("Kolumna zawiera karty. Najpierw je przenieś.");
        if (columns.Count(c => c.Category == column.Category) == 1) throw new DomainException($"Tablica musi mieć kolumnę kategorii „{Names.Of(column.Category)}”.");
        db.Columns.Remove(column);
        foreach (var c in columns.Where(c => c.Position > column.Position)) c.Position--;
        await db.SaveChangesAsync();
    }

    // ---------- Pomocnicze ----------

    private async Task<WorkItem> FindAsync(Guid id, ProjectRole[] allowed)
    {
        var item = await db.WorkItems.FirstOrDefaultAsync(w => w.Id == id) ?? throw new NotFoundException();
        await access.RequireEditableAsync(item.ProjectId, allowed);
        return item;
    }

    private static void EnsureVersion(WorkItem item, int version)
    {
        if (item.Version != version) throw new ConflictException();
    }

    private static void EnsurePhaseActive(Phase phase)
    {
        if (phase.Status == PhaseStatus.Active) return;
        // Przyjęcie warunkowe pozwala dokończyć zaległe zadania po odbiorze fazy.
        if (phase is { Status: PhaseStatus.Completed, Mode: PhaseMode.Waterfall, Gate.Decision: GateDecision.Conditional }) return;
        throw new DomainException(phase.Status == PhaseStatus.Planned
            ? $"Faza „{phase.Name}” jeszcze się nie rozpoczęła. Rozpocznij ją na stronie projektu."
            : $"Faza „{phase.Name}” jest w odbiorze lub zakończona.");
    }

    private static void EnsureWipLimit(ProjectGraph g, BoardColumn column, Guid phaseId, Guid? except)
    {
        if (column.WipLimit is not { } limit) return;
        var count = g.Items.Count(i => i.ColumnId == column.Id && i.PhaseId == phaseId && i.Id != except && (i.IsBacklogItem || g.Leaves(phaseId).Contains(i)));
        if (count >= limit) throw new DomainException($"Kolumna „{column.Name}” osiągnęła limit pracy w toku: {limit}.");
    }

    private static void ValidateParent(ProjectGraph g, WorkItem? item, WorkItemType type, Guid phaseId, Guid parentId)
    {
        var parent = g.Items.FirstOrDefault(i => i.Id == parentId && i.PhaseId == phaseId) ?? throw new DomainException("Element nadrzędny musi należeć do tej samej fazy.");
        if (type is WorkItemType.Story or WorkItemType.Bug)
        {
            if (parent.Type != WorkItemType.Epic) throw new DomainException("Historyjka może należeć tylko do epiku.");
            return;
        }
        if (type == WorkItemType.Epic) throw new DomainException("Epik nie ma elementu nadrzędnego.");
        if (parent.Type != WorkItemType.Task) throw new DomainException("Zadaniem nadrzędnym może być tylko zadanie.");
        if (!g.HasChildren(parent))
        {
            if (g.Links.Any(l => l.PredecessorId == parentId || l.SuccessorId == parentId))
                throw new DomainException($"Zadanie #{parent.Number} ma zależności. Usuń je, zanim stanie się zadaniem zbiorczym.");
            if (parent.ActualStart is not null) throw new DomainException($"Zadanie #{parent.Number} już trwa i nie może stać się zadaniem zbiorczym.");
        }
        for (var p = parent; p is not null; p = g.Items.FirstOrDefault(i => i.Id == p.ParentId))
            if (item is not null && p.Id == item.Id) throw new DomainException("Zadanie nie może być nadrzędne wobec samego siebie.");
    }
}
