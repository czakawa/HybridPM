using HybridPM.Planning;

namespace HybridPM.Core;

/// <summary>
/// Projekt pokazowy zgodny z przykładem z docs/02-model-hybrydowy.md.
/// Plan bazowy kończy się 12.05.2027. Drugi sprint jest gotowy do zamknięcia:
/// po wykonaniu ostatniej karty i zamknięciu sprintu odbiór wypada 26.05.2027, jak w dokumencie.
/// </summary>
public class DemoSeeder(AppDbContext db, PlanningService planning, AuditLog audit, ICurrentUser user)
{
    public async Task<Guid> CreateAsync(string code)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        var p = new Project
        {
            Code = code, Name = "Portal klienta", Status = ProjectStatus.Planned, Priority = Priority.High,
            StartDate = new(2027, 2, 1), StatusDate = new(2027, 2, 1), Deadline = new(2027, 5, 31),
            Description = "Projekt pokazowy: analiza i wdrożenie idą kaskadowo, a implementacja w dwutygodniowych sprintach."
        };
        db.Projects.Add(p);
        db.Members.Add(new ProjectMember { ProjectId = p.Id, UserId = user.Id, Role = ProjectRole.Manager });
        BoardColumn Col(int i, string name, ColumnCategory c, int? wip = null)
        {
            var column = new BoardColumn { ProjectId = p.Id, Position = i, Name = name, Category = c, WipLimit = wip };
            db.Columns.Add(column);
            return column;
        }
        var todo = Col(0, "Do zrobienia", ColumnCategory.Todo);
        Col(1, "W toku", ColumnCategory.Doing, 4);
        var review = Col(2, "Przegląd", ColumnCategory.Doing);
        var done = Col(3, "Gotowe", ColumnCategory.Done);

        Phase Ph(int i, string name, PhaseMode mode, double effort, params string[] criteria)
        {
            var phase = new Phase { ProjectId = p.Id, Position = i, Name = name, Mode = mode, PlannedEffort = effort, SprintLengthDays = 10, InitialVelocity = 30 };
            var gate = new Gate { PhaseId = phase.Id };
            db.Phases.Add(phase);
            db.Gates.Add(gate);
            for (var n = 0; n < criteria.Length; n++) db.GateCriteria.Add(new GateCriterion { GateId = gate.Id, Position = n, Text = criteria[n] });
            phase.Gate = gate;
            return phase;
        }
        var analysis = Ph(0, "Analiza i projekt", PhaseMode.Waterfall, 240, "Wymagania zatwierdzone przez klienta", "Architektura zatwierdzona");
        var build = Ph(1, "Implementacja", PhaseMode.Agile, 960, "Historyjki odebrane przez właściciela produktu", "Brak błędów blokujących");
        var release = Ph(2, "Testy i wdrożenie", PhaseMode.Waterfall, 240, "Testy akceptacyjne zaliczone", "Protokół odbioru podpisany");

        WorkItem Add(Phase phase, WorkItemType type, string title, int days = 1, double hours = 0, int? points = null, WorkItem? parent = null)
        {
            var item = new WorkItem
            {
                ProjectId = p.Id, PhaseId = phase.Id, ColumnId = todo.Id, Type = type, Title = title, Number = p.NextItemNumber,
                DurationDays = type == WorkItemType.Milestone ? 0 : days, EstimateHours = hours, StoryPoints = points,
                ParentId = parent?.Id, Position = p.NextItemNumber, BoardPosition = p.NextItemNumber
            };
            p.NextItemNumber++;
            db.WorkItems.Add(item);
            return item;
        }
        void Link(WorkItem from, WorkItem to, DependencyType type = DependencyType.FS, int lag = 0) =>
            db.Dependencies.Add(new Dependency { ProjectId = p.Id, PredecessorId = from.Id, SuccessorId = to.Id, Type = type, LagDays = lag });

        var a = Add(analysis, WorkItemType.Task, "Analiza wymagań", 10, 80);
        var b = Add(analysis, WorkItemType.Task, "Projekt architektury", 8, 120);
        var c = Add(analysis, WorkItemType.Task, "Przygotowanie środowiska", 5, 40);
        var d = Add(build, WorkItemType.AgileBlock, "Sprinty", 40);
        var e = Add(release, WorkItemType.Task, "Dokumentacja użytkownika", 15, 80);
        var f = Add(release, WorkItemType.Task, "Testy akceptacyjne", 10, 120);
        var g = Add(release, WorkItemType.Task, "Wdrożenie", 3, 40);
        var m = Add(release, WorkItemType.Milestone, "Odbiór końcowy");
        Link(a, b); Link(b, c, DependencyType.SS, 3); Link(b, d); Link(c, d); Link(d, e, DependencyType.FF, 2);
        Link(d, f); Link(e, g); Link(f, g); Link(g, m);

        var account = Add(build, WorkItemType.Epic, "Konto klienta");
        var orders = Add(build, WorkItemType.Epic, "Zamówienia");
        var documents = Add(build, WorkItemType.Epic, "Dokumenty i powiadomienia");
        WorkItem[] first =
        [
            Add(build, WorkItemType.Story, "Logowanie do portalu", points: 8, parent: account),
            Add(build, WorkItemType.Story, "Odzyskiwanie hasła", points: 5, parent: account),
            Add(build, WorkItemType.Story, "Profil klienta", points: 5, parent: account),
            Add(build, WorkItemType.Story, "Lista użytkowników firmy", points: 4, parent: account)
        ];
        WorkItem[] second =
        [
            Add(build, WorkItemType.Story, "Lista zamówień", points: 8, parent: orders),
            Add(build, WorkItemType.Story, "Szczegóły zamówienia", points: 5, parent: orders),
            Add(build, WorkItemType.Story, "Wyszukiwanie i filtry", points: 8, parent: orders),
            Add(build, WorkItemType.Bug, "Błędna strefa czasowa w historii logowań", points: 5, parent: account)
        ];
        foreach (var (title, points, epic) in new[]
        {
            ("Złożenie nowego zamówienia", 13, orders), ("Ponowienie zamówienia", 5, orders), ("Anulowanie zamówienia", 8, orders),
            ("Pobieranie faktur", 8, documents), ("Powiadomienia e-mail", 8, documents), ("Zgłoszenia serwisowe", 13, documents),
            ("Eksport zamówień", 8, documents), ("Regulamin i zgody", 9, account)
        }) Add(build, WorkItemType.Story, title, points: points, parent: epic);

        // Plan bazowy powstaje przed rozpoczęciem prac.
        var graph = await planning.RecalculateAsync(p.Id);
        var baseline = new Baseline { ProjectId = p.Id, Name = "Plan zatwierdzony", ProjectFinish = p.ExpectedFinish };
        db.Baselines.Add(baseline);
        foreach (var i in graph.Items.Where(i => i.IsWaterfall || i.Type == WorkItemType.AgileBlock))
            db.BaselineItems.Add(new BaselineItem { BaselineId = baseline.Id, WorkItemId = i.Id, StartDate = i.PlannedStart!.Value, FinishDate = i.PlannedFinish!.Value });

        // Przebieg do końca drugiego sprintu.
        foreach (var item in new[] { a, b, c })
            (item.ActualStart, item.ActualFinish, item.PercentComplete, item.ColumnId) = (item.PlannedStart, item.PlannedFinish, 100, done.Id);
        analysis.Status = PhaseStatus.Completed;
        foreach (var gate in new[] { analysis.Gate! })
        {
            (gate.Decision, gate.DecidedById, gate.DecidedAt) = (GateDecision.Accepted, user.Id, DateTime.UtcNow);
            foreach (var criterion in gate.Criteria) criterion.IsMet = true;
        }
        build.Status = PhaseStatus.Active;
        var s1 = new Sprint { PhaseId = build.Id, Number = 1, Goal = "Klient loguje się i zarządza kontem", StartDate = new(2027, 2, 25), EndDate = new(2027, 3, 10), Status = SprintStatus.Closed, CommittedPoints = 22, CompletedPoints = 22 };
        var s2 = new Sprint { PhaseId = build.Id, Number = 2, Goal = "Klient przegląda swoje zamówienia", StartDate = new(2027, 3, 11), EndDate = new(2027, 3, 24), Status = SprintStatus.Active, CommittedPoints = 26 };
        db.Sprints.AddRange(s1, s2);
        DateOnly[] firstDays = [new(2027, 3, 2), new(2027, 3, 4), new(2027, 3, 8), new(2027, 3, 10)];
        DateOnly[] secondDays = [new(2027, 3, 16), new(2027, 3, 18), new(2027, 3, 23), new(2027, 3, 24)];
        for (var i = 0; i < 4; i++)
        {
            (first[i].SprintId, first[i].ColumnId, first[i].ActualStart, first[i].ActualFinish, first[i].PercentComplete) = (s1.Id, done.Id, s1.StartDate, firstDays[i], 100);
            (second[i].SprintId, second[i].ColumnId, second[i].ActualStart, second[i].ActualFinish, second[i].PercentComplete) = (s2.Id, done.Id, s2.StartDate, secondDays[i], 100);
        }
        // Ostatnia karta czeka w przeglądzie: do pokazania przeciągnięcia przed zamknięciem sprintu.
        (second[3].ColumnId, second[3].ActualFinish, second[3].PercentComplete) = (review.Id, null, 0);
        db.Allocations.Add(new PhaseAllocation { PhaseId = build.Id, UserId = user.Id, Percent = 80 });
        foreach (var (item, hours) in new[] { (a, 80d), (b, 80d), (e, 60d), (f, 90d), (g, 24d) })
            db.Assignments.Add(new Assignment { WorkItemId = item.Id, UserId = user.Id, Hours = hours });
        foreach (var item in second) db.Assignments.Add(new Assignment { WorkItemId = item.Id, UserId = user.Id });
        p.Status = ProjectStatus.Active;
        p.StatusDate = new(2027, 3, 24);
        audit.Add(p.Id, null, "Utworzono projekt pokazowy");
        await planning.RecalculateAsync(p.Id);
        await tx.CommitAsync();
        return p.Id;
    }
}
