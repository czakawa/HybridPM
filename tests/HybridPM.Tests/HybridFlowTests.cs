using HybridPM.Core;
using HybridPM.Planning;
using Microsoft.EntityFrameworkCore;

namespace HybridPM.Tests;

/// <summary>Testy integracyjne serwisów na tymczasowej bazie SQLite.</summary>
public sealed class TestApp : IDisposable
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"hybridpm-{Guid.NewGuid():N}.db");
    private readonly DbContextOptions<AppDbContext> _options;

    public TestUser User { get; } = new();
    public string Uploads { get; } = Path.Combine(Path.GetTempPath(), $"hybridpm-{Guid.NewGuid():N}");

    public TestApp()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={_file};Pooling=False").Options;
        using var db = new AppDbContext(_options);
        db.Database.EnsureCreated();
        db.Users.Add(new AppUser { Id = User.Id, Email = "test@example.com", NormalizedEmail = "TEST@EXAMPLE.COM", DisplayName = User.Name });
        db.SaveChanges();
    }

    /// <summary>Nowy kontekst bazy przy każdym wywołaniu, tak jak przy osobnych żądaniach HTTP.</summary>
    public Scope New() => new(_options, User, new FileStorage(Uploads));

    /// <summary>Dodaje drugą osobę i, jeśli podano rolę, włącza ją do projektu.</summary>
    public async Task<Guid> AddPersonAsync(Guid? projectId = null, ProjectRole role = ProjectRole.Member, string name = "Jan Kowal")
    {
        var s = New();
        var person = new AppUser { Email = $"{Guid.NewGuid():N}@example.com", DisplayName = name };
        person.NormalizedEmail = person.Email.ToUpperInvariant();
        s.Db.Users.Add(person);
        await s.Db.SaveChangesAsync();
        if (projectId is { } id) await s.Projects.SetMemberAsync(id, person.Id, role);
        return person.Id;
    }

    /// <summary>Wykonuje czynność jako inna osoba.</summary>
    public async Task AsAsync(Guid userId, Func<Task> action)
    {
        var previous = User.Id;
        User.Id = userId;
        try { await action(); } finally { User.Id = previous; }
    }

    public void Dispose()
    {
        try { File.Delete(_file); if (Directory.Exists(Uploads)) Directory.Delete(Uploads, true); } catch (IOException) { }
    }

    public sealed class TestUser : ICurrentUser
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Name => "Test";
        public bool IsAdmin { get; set; }
    }

    public sealed class Scope
    {
        public AppDbContext Db { get; }
        public ProjectService Projects { get; }
        public WorkItemService Items { get; }
        public SprintService Sprints { get; }
        public PlanningService Planning { get; }
        public ReportService Reports { get; }
        public DemoSeeder Demo { get; }
        public NotificationService Notifications { get; }
        public AttachmentService Files { get; }
        public ResourceService Resources { get; }
        public PersonalDataService PersonalData { get; }
        public CatalogService Catalog { get; }
        public CostService Costs { get; }
        public ProjectReportService ProjectReports { get; }

        public Scope(DbContextOptions<AppDbContext> options, ICurrentUser user, FileStorage storage)
        {
            Db = new AppDbContext(options);
            var access = new AccessService(Db, user);
            var audit = new AuditLog(Db, user);
            Notifications = new NotificationService(Db, user);
            Planning = new PlanningService(Db, access, audit, Notifications);
            Projects = new ProjectService(Db, access, Planning, audit, user);
            Items = new WorkItemService(Db, access, Planning, audit, user, Notifications, storage);
            Sprints = new SprintService(Db, access, Planning, audit);
            Reports = new ReportService(Db, user);
            Demo = new DemoSeeder(Db, Planning, audit, user);
            Files = new AttachmentService(Db, access, audit, user, storage);
            Resources = new ResourceService(Db, access, audit, user);
            PersonalData = new PersonalDataService(Db, user, audit);
            Catalog = new CatalogService(Db, user);
            Costs = new CostService(Db, access, audit);
            ProjectReports = new ProjectReportService(Db, Costs, Planning, user);
        }
    }
}

public class HybridFlowTests
{
    private static ProjectData Data(string code = "TST") => new(code, "Test", null, new(2027, 2, 1), null, new(2027, 2, 1), Priority.Normal, null);

    /// <summary>Najważniejszy test pracy: tempo sprintów zmienia termin prac kaskadowych.</summary>
    [Fact]
    public async Task Po_dwoch_sprintach_odbior_wypada_26_maja_zamiast_12()
    {
        using var app = new TestApp();
        var id = await app.New().Demo.CreateAsync("DEMO");
        var baseline = await app.New().Planning.LatestBaselineAsync(id);
        Assert.Equal(new DateOnly(2027, 5, 12), baseline!.ProjectFinish!.Value);

        var s = app.New();
        var card = await s.Db.WorkItems.FirstAsync(w => w.Type == WorkItemType.Bug);
        var done = await s.Db.Columns.FirstAsync(c => c.Category == ColumnCategory.Done);
        await s.Items.MoveAsync(card.Id, done.Id, 0, card.Version);

        var sprint = await app.New().Db.Sprints.FirstAsync(x => x.Status == SprintStatus.Active);
        var result = await app.New().Sprints.CloseAsync(sprint.Id);
        Assert.Equal(26, result.Completed);
        Assert.Equal(0, result.Returned);

        var project = await app.New().Db.Projects.FirstAsync(p => p.Id == id);
        Assert.Equal(new DateOnly(2027, 5, 26), project.ExpectedFinish!.Value);
        Assert.Equal(new DateOnly(2027, 5, 26), project.OptimisticFinish!.Value);
        Assert.Equal(new DateOnly(2027, 6, 10), project.PessimisticFinish!.Value);

        var g = await ProjectGraph.LoadAsync(app.New().Db, id);
        Assert.Equal(0.433, g.Progress(), 3);
        var tests = g.Items.First(i => i.Title == "Testy akceptacyjne");
        Assert.Equal(new DateOnly(2027, 5, 10), tests.PlannedStart!.Value);
        Assert.True(tests.IsCritical);
    }

    [Fact]
    public async Task Niewykonane_elementy_wracaja_do_backlogu()
    {
        using var app = new TestApp();
        await app.New().Demo.CreateAsync("DEMO");
        var sprint = await app.New().Db.Sprints.FirstAsync(x => x.Status == SprintStatus.Active);
        var result = await app.New().Sprints.CloseAsync(sprint.Id);
        Assert.Equal(21, result.Completed);
        Assert.Equal(1, result.Returned);
        var bug = await app.New().Db.WorkItems.FirstAsync(w => w.Type == WorkItemType.Bug);
        Assert.Null(bug.SprintId);
        Assert.Null(bug.ActualStart);
        await Assert.ThrowsAsync<ConflictException>(() => app.New().Sprints.CloseAsync(sprint.Id));
    }

    [Fact]
    public async Task Wiekszy_zakres_przesuwa_termin()
    {
        using var app = new TestApp();
        var id = await app.New().Demo.CreateAsync("DEMO");
        var sprint = await app.New().Db.Sprints.FirstAsync(x => x.Status == SprintStatus.Active);
        await app.New().Sprints.CloseAsync(sprint.Id); // prędkość 21,5; zostaje 77 pkt, czyli 4 sprinty
        var before = (await app.New().Db.Projects.FirstAsync(p => p.Id == id)).ExpectedFinish!.Value;
        var phase = await app.New().Db.Phases.FirstAsync(p => p.Mode == PhaseMode.Agile);
        await app.New().Items.CreateAsync(phase.Id, WorkItemType.Story, "Nowa funkcja", points: 20);
        var after = (await app.New().Db.Projects.FirstAsync(p => p.Id == id)).ExpectedFinish!.Value;
        Assert.True(after > before);
    }

    [Fact]
    public async Task Szablony_tworza_spojny_harmonogram()
    {
        foreach (var template in Enum.GetValues<ProjectTemplate>())
        {
            using var app = new TestApp();
            var id = await app.New().Projects.CreateAsync(Data(), template);
            var project = await app.New().Db.Projects.FirstAsync(p => p.Id == id);
            Assert.Equal(template != ProjectTemplate.Empty, project.ExpectedFinish is not null);
        }
    }

    [Fact]
    public async Task Bramka_blokuje_nastepna_faze()
    {
        using var app = new TestApp();
        var id = await app.New().Projects.CreateAsync(Data(), ProjectTemplate.Hybrid);
        var phases = await app.New().Db.Phases.Where(p => p.ProjectId == id).OrderBy(p => p.Position).ToListAsync();
        await Assert.ThrowsAsync<DomainException>(() => app.New().Projects.StartPhaseAsync(phases[1].Id));
        await app.New().Projects.StartPhaseAsync(phases[0].Id);
        await app.New().Projects.FinishPhaseAsync(phases[0].Id);
        await Assert.ThrowsAsync<DomainException>(() => app.New().Projects.DecideAsync(phases[0].Id, GateDecision.Accepted, null, []));
        await Assert.ThrowsAsync<DomainException>(() => app.New().Projects.DecideAsync(phases[0].Id, GateDecision.Conditional, " ", []));
        await app.New().Projects.DecideAsync(phases[0].Id, GateDecision.Conditional, "Uzupełnimy w pierwszym sprincie", []);
        await app.New().Projects.StartPhaseAsync(phases[1].Id);

        // Po przyjęciu warunkowym zaległe zadanie nadal można dokończyć, a zapasy pozostają poprawne.
        var late = await app.New().Db.WorkItems.FirstAsync(w => w.Title == "Analiza wymagań");
        Assert.True(late.TotalFloat >= 0);
        await app.New().Items.UpdateScheduleAsync(late.Id, new ScheduleChange(Percent: 100));
        var secondId = phases[1].Id;
        Assert.Equal(PhaseStatus.Active, (await app.New().Db.Phases.FirstAsync(p => p.Id == secondId)).Status);
    }

    [Fact]
    public async Task Tablica_i_harmonogram_sa_zgodne()
    {
        using var app = new TestApp();
        var id = await app.New().Projects.CreateAsync(Data(), ProjectTemplate.Hybrid);
        var phase = await app.New().Db.Phases.Where(p => p.ProjectId == id).OrderBy(p => p.Position).FirstAsync();
        var task = await app.New().Db.WorkItems.FirstAsync(w => w.Title == "Analiza wymagań");
        var done = await app.New().Db.Columns.FirstAsync(c => c.Category == ColumnCategory.Done);
        await Assert.ThrowsAsync<DomainException>(() => app.New().Items.MoveAsync(task.Id, done.Id, 0, task.Version));
        await app.New().Projects.StartPhaseAsync(phase.Id);
        await app.New().Items.MoveAsync(task.Id, done.Id, 0, task.Version);

        var moved = await app.New().Db.WorkItems.FirstAsync(w => w.Id == task.Id);
        Assert.Equal(100, moved.PercentComplete);
        Assert.Equal(new DateOnly(2027, 2, 1), moved.ActualFinish!.Value);
        await Assert.ThrowsAsync<ConflictException>(() => app.New().Items.MoveAsync(task.Id, done.Id, 0, task.Version));

        await app.New().Items.UpdateScheduleAsync(task.Id, new ScheduleChange(Percent: 40));
        var back = await app.New().Db.WorkItems.Include(w => w.Column).FirstAsync(w => w.Id == task.Id);
        Assert.Equal(ColumnCategory.Doing, back.Column.Category);
        Assert.Equal(40, back.PercentComplete);
        Assert.Null(back.ActualFinish);
    }

    [Fact]
    public async Task Cykl_nie_zmienia_danych()
    {
        using var app = new TestApp();
        await app.New().Projects.CreateAsync(Data(), ProjectTemplate.Waterfall);
        var first = await app.New().Db.WorkItems.FirstAsync(w => w.Number == 1);
        var before = await app.New().Db.Dependencies.CountAsync();
        var e = await Assert.ThrowsAsync<DomainException>(() => app.New().Items.UpdateScheduleAsync(first.Id, new ScheduleChange(Predecessors: "4")));
        Assert.Contains("cykl", e.Message);
        Assert.Equal(before, await app.New().Db.Dependencies.CountAsync());
    }

    [Fact]
    public async Task Hierarchia_wylicza_zadanie_zbiorcze()
    {
        using var app = new TestApp();
        var id = await app.New().Projects.CreateAsync(Data(), ProjectTemplate.Empty);
        await app.New().Projects.AddPhaseAsync(id, new PhaseData("Faza", PhaseMode.Waterfall, 100, 10, 20, 3, false, false, null));
        var phase = await app.New().Db.Phases.FirstAsync(p => p.ProjectId == id);
        var parent = await app.New().Items.CreateAsync(phase.Id, WorkItemType.Task, "Zbiorcze");
        var a = await app.New().Items.CreateAsync(phase.Id, WorkItemType.Task, "A");
        var b = await app.New().Items.CreateAsync(phase.Id, WorkItemType.Task, "B");
        await app.New().Items.IndentAsync(a.Id, true);
        await app.New().Items.IndentAsync(b.Id, true);
        await app.New().Items.UpdateScheduleAsync(a.Id, new ScheduleChange(Duration: 5));
        await app.New().Items.UpdateScheduleAsync(b.Id, new ScheduleChange(Duration: 3, Predecessors: $"{a.Number}FS+1"));
        var summary = await app.New().Db.WorkItems.FirstAsync(w => w.Id == parent.Id);
        Assert.Equal(9, summary.DurationDays);
        Assert.Equal(new DateOnly(2027, 2, 11), summary.PlannedFinish!.Value);
    }

    [Fact]
    public async Task Uprawnienia_zaleza_od_roli_w_projekcie()
    {
        using var app = new TestApp();
        var id = await app.New().Projects.CreateAsync(Data(), ProjectTemplate.Hybrid);
        var s = app.New();
        var other = new AppUser { Email = "b@example.com", NormalizedEmail = "B@EXAMPLE.COM", DisplayName = "Inna Osoba" };
        s.Db.Users.Add(other);
        await s.Db.SaveChangesAsync();
        await s.Projects.SetMemberAsync(id, other.Id, ProjectRole.Viewer);
        await Assert.ThrowsAsync<DomainException>(() => app.New().Projects.RemoveMemberAsync(id, app.User.Id)); // ostatni kierownik
        var task = await app.New().Db.WorkItems.FirstAsync(w => w.Number == 1);

        app.User.Id = other.Id;
        await Assert.ThrowsAsync<ForbiddenException>(() => app.New().Items.CommentAsync(task.Id, "Nie wolno"));
        Assert.NotNull(await app.New().Items.GetAsync(task.Id));
        app.User.Id = Guid.NewGuid();
        await Assert.ThrowsAsync<NotFoundException>(() => app.New().Items.GetAsync(task.Id));
    }

    [Fact]
    public async Task Obciazenie_laczy_godziny_i_procenty()
    {
        using var app = new TestApp();
        await app.New().Demo.CreateAsync("DEMO");
        var load = await app.New().Reports.WorkloadAsync([app.User.Id], new(2027, 2, 1), 5);
        Assert.Equal(40d, load.Rows[0].Weeks[0].Hours);  // Analiza: 80 h na 10 dni
        Assert.Equal(100, load.Rows[0].Weeks[0].Percent);
        // Tydzień 22–26.02: 3 dni Projektu architektury po 10 h i 2 dni sprintu po 6,4 h.
        Assert.Equal(42.8, load.Rows[0].Weeks[3].Hours, 1);
    }

    [Theory]
    [InlineData("3", 3, DependencyType.FS, 0)]
    [InlineData("3FS+2", 3, DependencyType.FS, 2)]
    [InlineData("12 ss - 1", 12, DependencyType.SS, -1)]
    [InlineData("7ZZ+3", 7, DependencyType.FF, 3)]
    public void Zapis_poprzednikow(string text, int number, DependencyType type, int lag)
    {
        var p = PredecessorParser.Parse(text)[0];
        Assert.Equal(new PredecessorRef(number, type, lag), p);
        Assert.Equal(p, PredecessorParser.Parse(PredecessorParser.Format(p.Number, p.Type, p.Lag))[0]);
    }

    [Fact]
    public void Bledny_zapis_poprzednikow_jest_odrzucany()
    {
        Assert.Throws<DomainException>(() => PredecessorParser.Parse("abc"));
        Assert.Throws<DomainException>(() => PredecessorParser.Parse("3;3SS"));
        Assert.Empty(PredecessorParser.Parse(" "));
    }
}
