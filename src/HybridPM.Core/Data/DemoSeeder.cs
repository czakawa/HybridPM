using HybridPM.Planning;
using Microsoft.EntityFrameworkCore;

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
            Description = "Projekt pokazowy: analiza i wdrożenie idą kaskadowo, a implementacja w dwutygodniowych sprintach.",
            Budget = 150_000m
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
        await AddCostsAsync(p, analysis, build, release, a, c, f, g);
        audit.Add(p.Id, null, "Utworzono projekt pokazowy");
        await planning.RecalculateAsync(p.Id);
        await tx.CommitAsync();
        return p.Id;
    }

    // ---------- Kosztorys i ryzyka ----------

    private async Task AddCostsAsync(Project p, Phase analysis, Phase build, Phase release, WorkItem a, WorkItem c, WorkItem f, WorkItem g)
    {
        var catalog = await SeedCatalogAsync();
        CatalogItem Find(string code) => catalog.First(i => i.Code == code);
        void Cost(Phase phase, WorkItem? step, string code, decimal quantity, DateOnly? incurred = null)
        {
            var i = Find(code);
            db.CostItems.Add(new CostItem
            {
                ProjectId = p.Id, PhaseId = phase.Id, WorkItemId = step?.Id, CatalogItemId = i.Id, Kind = i.Kind, Code = i.Code, Name = i.Name,
                Unit = i.Unit, Quantity = quantity, UnitPrice = i.UnitPrice, IncurredOn = incurred
            });
        }
        Cost(analysis, a, "RBH-ANAL", 80, new(2027, 2, 12));
        Cost(analysis, c, "SRV-VM", 4, new(2027, 2, 24));
        Cost(analysis, c, "LIC-IDE", 3, new(2027, 2, 24));
        Cost(build, null, "RBH-DEV", 160, new(2027, 3, 24));
        Cost(build, null, "RBH-DEV", 320);
        Cost(release, f, "USL-PENTEST", 1);
        Cost(release, g, "SZK-DZIEN", 2);
        db.CostItems.Add(new CostItem { ProjectId = p.Id, PhaseId = release.Id, WorkItemId = g.Id, Kind = CostKind.Other, Name = "Dojazdy i noclegi wdrożeniowców", Unit = "kpl", Quantity = 1, UnitPrice = 2_400 });

        void Risk(int n, string title, Phase? phase, int probability, int impact, decimal cost, RiskStatus status, string? response = null) =>
            db.Risks.Add(new Risk { ProjectId = p.Id, Number = n, Title = title, PhaseId = phase?.Id, Probability = probability, Impact = impact, CostImpact = cost, Status = status, Response = response, OwnerId = user.Id });
        Risk(1, "Klient rozszerza zakres w trakcie sprintów", build, 4, 3, 20_000, RiskStatus.Mitigating, "Zmiany tylko przez backlog, po ocenie właściciela produktu");
        Risk(2, "Odejście kluczowego programisty", build, 2, 4, 30_000, RiskStatus.Open, "Przegląd kodu w parach, dokumentacja modułów");
        Risk(3, "Opóźnione dane testowe od klienta", release, 3, 3, 8_000, RiskStatus.Open, "Zamówić dane przy zamknięciu analizy");
        Risk(4, "Awaria serwera testowego", analysis, 1, 2, 3_000, RiskStatus.Closed);
    }

    /// <summary>Przykładowy cennik, tylko gdy katalog jest pusty, z zestawem części do szafy sterowniczej.</summary>
    private async Task<List<CatalogItem>> SeedCatalogAsync()
    {
        var existing = await db.CatalogItems.ToListAsync();
        (string Code, string Name, string Category, CostKind Kind, string Unit, decimal Price)[] rows =
        [
            ("RBH-ANAL", "Roboczogodzina analityka", "Robocizna", CostKind.Labor, "h", 150),
            ("RBH-DEV", "Roboczogodzina programisty", "Robocizna", CostKind.Labor, "h", 150),
            ("RBH-MONT", "Roboczogodzina montażu szafy", "Robocizna", CostKind.Labor, "h", 95),
            ("SRV-VM", "Serwer wirtualny, miesiąc", "Infrastruktura IT", CostKind.Service, "mies.", 450),
            ("LIC-IDE", "Licencja środowiska programistycznego, rok", "Infrastruktura IT", CostKind.Material, "szt.", 1_200),
            ("USL-PENTEST", "Testy bezpieczeństwa aplikacji", "Usługi", CostKind.Service, "kpl", 8_000),
            ("SZK-DZIEN", "Szkolenie użytkowników, dzień", "Usługi", CostKind.Service, "dzień", 2_400),
            ("OBU-8060", "Obudowa stalowa 800×600×300 IP55", "Szafy i obudowy", CostKind.Material, "szt.", 1_450),
            ("PLC-CPU", "Sterownik PLC, CPU 24 V DC", "Automatyka", CostKind.Material, "szt.", 3_200),
            ("PLC-DI16", "Moduł 16 wejść cyfrowych", "Automatyka", CostKind.Material, "szt.", 690),
            ("PLC-DO16", "Moduł 16 wyjść cyfrowych", "Automatyka", CostKind.Material, "szt.", 780),
            ("ZAS-24-10", "Zasilacz 24 V DC 10 A", "Zasilanie", CostKind.Material, "szt.", 520),
            ("ROZ-3P-25", "Rozłącznik główny 3P 25 A", "Aparatura", CostKind.Material, "szt.", 210),
            ("WYL-C10", "Wyłącznik nadprądowy C10 1P", "Aparatura", CostKind.Material, "szt.", 28),
            ("STY-4KW", "Stycznik 4 kW, cewka 24 V DC", "Aparatura", CostKind.Material, "szt.", 145),
            ("WYL-SIL-4A", "Wyłącznik silnikowy 2,5–4 A", "Aparatura", CostKind.Material, "szt.", 220),
            ("KOR-4060", "Korytko grzebieniowe 40×60", "Osprzęt", CostKind.Material, "m", 18),
            ("SZY-TS35", "Szyna montażowa TS35", "Osprzęt", CostKind.Material, "m", 12),
            ("ZLA-2.5", "Złączka szynowa 2,5 mm²", "Osprzęt", CostKind.Material, "szt.", 3.2m),
            ("PRZ-LGY-1.5", "Przewód LgY 1,5 mm²", "Osprzęt", CostKind.Material, "m", 1.9m)
        ];
        if (existing.Count > 0) return existing;
        var items = rows.Select(r => new CatalogItem { Code = r.Code, Name = r.Name, Category = r.Category, Kind = r.Kind, Unit = r.Unit, UnitPrice = r.Price, Supplier = "cennik przykładowy" }).ToList();
        db.CatalogItems.AddRange(items);
        var kit = new CatalogKit { Name = "Szafa sterownicza 400 V", Description = "Przykład: obudowa, PLC z modułami, zasilanie 24 V, zabezpieczenia dla 4 napędów, osprzęt i montaż" };
        db.CatalogKits.Add(kit);
        foreach (var (code, qty) in new (string, decimal)[]
        {
            ("OBU-8060", 1), ("PLC-CPU", 1), ("PLC-DI16", 2), ("PLC-DO16", 1), ("ZAS-24-10", 1), ("ROZ-3P-25", 1), ("WYL-C10", 6),
            ("STY-4KW", 4), ("WYL-SIL-4A", 4), ("KOR-4060", 6), ("SZY-TS35", 4), ("ZLA-2.5", 80), ("PRZ-LGY-1.5", 150), ("RBH-MONT", 40)
        })
            db.CatalogKitLines.Add(new CatalogKitLine { KitId = kit.Id, CatalogItemId = items.First(i => i.Code == code).Id, Quantity = qty });
        return items;
    }
}
