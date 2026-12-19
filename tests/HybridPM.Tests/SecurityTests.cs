using System.Text;
using HybridPM.Core;
using HybridPM.Planning;
using Microsoft.EntityFrameworkCore;

namespace HybridPM.Tests;

/// <summary>Walidacja na serwerze i ochrona danych. Każdy test odpowiada luce znalezionej w przeglądzie z 19.12.2026.</summary>
public class SecurityTests
{
    private static ProjectData Data(DateOnly? start = null) => new("TST", "Test", null, start ?? new(2027, 2, 1), null, new(2027, 2, 1), Priority.Normal, null);
    private static Task<DomainException> Rejected(Func<Task> action) => Assert.ThrowsAsync<DomainException>(action);

    private static async Task<(Guid Project, WorkItem First, WorkItem Second)> WaterfallAsync(TestApp app)
    {
        var id = await app.New().Projects.CreateAsync(Data(), ProjectTemplate.Waterfall);
        var items = await app.New().Db.WorkItems.Where(w => w.ProjectId == id).OrderBy(w => w.Number).ToListAsync();
        return (id, items[0], items[1]);
    }

    [Fact]
    public async Task Za_dlugi_tekst_jest_odrzucany_na_serwerze()
    {
        using var app = new TestApp();
        var (_, item, _) = await WaterfallAsync(app);
        await Rejected(() => app.New().Items.UpdateScheduleAsync(item.Id, new ScheduleChange(Title: new string('A', 251))));
        await Rejected(() => app.New().Items.CommentAsync(item.Id, new string('B', 4001)));
        await Rejected(() => app.New().Items.UpdateAsync(item.Id, new CardData("T", new string('C', 10_001), Priority.Normal, null, null, item.EstimateHours, null, null, item.Version)));
        Assert.Equal(item.Title, (await app.New().Db.WorkItems.FirstAsync(w => w.Id == item.Id)).Title);
    }

    [Theory]
    [InlineData("0001-01-01")]
    [InlineData("1999-12-31")]
    [InlineData("9999-12-31")]
    public async Task Skrajne_daty_sa_odrzucane(string text)
    {
        using var app = new TestApp();
        var date = DateOnly.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
        await Rejected(() => app.New().Projects.CreateAsync(Data(date), ProjectTemplate.Hybrid));
        var (_, item, _) = await WaterfallAsync(app);
        await Rejected(() => app.New().Items.UpdateScheduleAsync(item.Id, new ScheduleChange(Start: date)));
        await Rejected(() => app.New().Items.UpdateScheduleAsync(item.Id, new ScheduleChange(Finish: date)));
        await Rejected(() => app.New().Resources.AddAbsenceAsync(app.User.Id, date, date));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(100_001)]
    [InlineData(1e308)]
    [InlineData(double.NaN)]
    public async Task Nierealne_godziny_sa_odrzucane(double hours)
    {
        using var app = new TestApp();
        var (_, item, _) = await WaterfallAsync(app);
        await Rejected(() => app.New().Items.UpdateScheduleAsync(item.Id, new ScheduleChange(Hours: hours)));
        await Rejected(() => app.New().Items.AssignAsync(item.Id, app.User.Id, hours));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1001)]
    public async Task Nierealne_punkty_sa_odrzucane(int points)
    {
        using var app = new TestApp();
        var id = await app.New().Projects.CreateAsync(Data(), ProjectTemplate.Scrum);
        var phase = await app.New().Db.Phases.FirstAsync(p => p.ProjectId == id);
        await Rejected(() => app.New().Items.CreateAsync(phase.Id, WorkItemType.Story, "Historyjka", points: points));
    }

    [Fact]
    public async Task Nieistniejacy_typ_zaleznosci_jest_odrzucany()
    {
        using var app = new TestApp();
        var id = await app.New().Projects.CreateAsync(Data(), ProjectTemplate.Empty);
        await app.New().Projects.AddPhaseAsync(id, new PhaseData("Faza", PhaseMode.Waterfall, 10, 10, 20, 3, false, false, null));
        var phase = await app.New().Db.Phases.FirstAsync(p => p.ProjectId == id);
        var a = await app.New().Items.CreateAsync(phase.Id, WorkItemType.Task, "A");
        var b = await app.New().Items.CreateAsync(phase.Id, WorkItemType.Task, "B");
        await Rejected(() => app.New().Planning.AddDependencyAsync(id, a.Id, b.Id, (DependencyType)77, 0));
    }

    [Fact]
    public async Task Osoba_usunieta_z_zespolu_nie_dostaje_juz_tresci_projektu()
    {
        using var app = new TestApp();
        var (id, item, _) = await WaterfallAsync(app);
        var person = await app.AddPersonAsync(id);
        await app.New().Items.AssignAsync(item.Id, person, 4);
        await app.New().Items.CommentAsync(item.Id, "pierwszy");
        Assert.NotEmpty(await app.New().Db.Notifications.Where(n => n.UserId == person).ToListAsync());

        await app.New().Projects.RemoveMemberAsync(id, person);
        await app.New().Items.CommentAsync(item.Id, "drugi");
        Assert.Empty(await app.New().Db.Notifications.Where(n => n.UserId == person).ToListAsync());
        Assert.Empty(await app.New().Db.Assignments.Where(a => a.UserId == person).ToListAsync());
    }

    [Fact]
    public async Task Program_nie_udaje_dokumentu()
    {
        using var app = new TestApp();
        var (id, _, _) = await WaterfallAsync(app);
        Task Add(string name, byte[] content) => app.New().Files.AddAsync(id, null, name, content.Length, new MemoryStream(content));
        var program = "MZ program udający dokument"u8.ToArray();
        foreach (var name in new[] { "faktura.pdf", "notatka.txt", "umowa.docx", "zdjecie.png" }) await Rejected(() => Add(name, program));
        await Add("dobry.pdf", "%PDF-1.7 tresc"u8.ToArray());
        Assert.Single(await app.New().Files.OfProjectAsync(id));
    }

    [Theory]
    [InlineData("Haslo12345!", false)]
    [InlineData("qwerty123456", false)]
    [InlineData("1234567890", false)]
    [InlineData("kowalski-2026", false)]
    [InlineData("jan.k.mojekonto", false)]
    [InlineData("zielony rower pod mostem 7", true)]
    public void Latwe_hasla_sa_odrzucane(string password, bool accepted) =>
        Assert.Equal(accepted, PasswordRules.Problem(password, new AppUser { DisplayName = "Jan Kowalski", Email = "jan.k@example.com" }) is null);

    /// <summary>Prędkość bliska zera nie może zatrzymać obliczeń.</summary>
    [Fact]
    public void Prognoza_ma_gorna_granice()
    {
        var forecast = AgileForecaster.Forecast(new AgilePhaseData(1_000_000, [], 0.0001, 3, 60));
        Assert.Equal(AgileForecaster.MaxSprints, forecast.ExpectedSprints);
        Assert.True(new WorkCalendar(new DateOnly(2099, 12, 31)).ToDate(int.MaxValue).Year < 2150);
    }

    /// <summary>SQLite starszy niż 3.50.2 ma lukę CVE-2025-6965. Biblioteka przychodzi razem z EF Core.</summary>
    [Fact]
    public async Task Biblioteka_SQLite_nie_ma_znanej_luki()
    {
        using var app = new TestApp();
        var versions = await app.New().Db.Database.SqlQueryRaw<string>("SELECT sqlite_version() AS \"Value\"").ToListAsync();
        Assert.True(Version.Parse(versions[0]) >= new Version(3, 50, 2), $"SQLite {versions[0]}: zaktualizuj pakiet Microsoft.EntityFrameworkCore.Sqlite.");
    }
}
