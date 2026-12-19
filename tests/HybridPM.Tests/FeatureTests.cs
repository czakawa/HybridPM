using System.Text;
using HybridPM.Core;
using Microsoft.EntityFrameworkCore;

namespace HybridPM.Tests;

/// <summary>Tablica, załączniki, powiadomienia, powiązania, nieobecności i dane osobowe.</summary>
public class FeatureTests
{
    private static ProjectData Data => new("TST", "Test", null, new(2027, 2, 1), null, new(2027, 2, 1), Priority.Normal, null);
    private static Stream Text(string content) => new MemoryStream(Encoding.UTF8.GetBytes(content));

    private static async Task<Guid> HybridAsync(TestApp app)
    {
        var id = await app.New().Projects.CreateAsync(Data, ProjectTemplate.Hybrid);
        var phase = await app.New().Db.Phases.OrderBy(p => p.Position).FirstAsync(p => p.ProjectId == id);
        await app.New().Projects.StartPhaseAsync(phase.Id);
        return id;
    }

    [Fact]
    public async Task Limit_pracy_w_toku_zatrzymuje_kolejna_karte()
    {
        using var app = new TestApp();
        var id = await HybridAsync(app);
        var doing = await app.New().Db.Columns.FirstAsync(c => c.Name == "W toku");
        await app.New().Items.SaveColumnAsync(id, doing.Id, "W toku", ColumnCategory.Doing, 1);
        var first = await app.New().Db.WorkItems.FirstAsync(w => w.Number == 1);
        var second = await app.New().Db.WorkItems.FirstAsync(w => w.Number == 2);
        await app.New().Items.MoveAsync(first.Id, doing.Id, 0, first.Version);
        var e = await Assert.ThrowsAsync<DomainException>(() => app.New().Items.MoveAsync(second.Id, doing.Id, 0, second.Version));
        Assert.Contains("limit", e.Message);
    }

    [Fact]
    public async Task Kolumny_mozna_dodac_i_usunac_ale_nie_ostatnia_w_kategorii()
    {
        using var app = new TestApp();
        var id = await HybridAsync(app);
        await app.New().Items.SaveColumnAsync(id, null, "Testy", ColumnCategory.Doing, null);
        var columns = await app.New().Db.Columns.OrderBy(c => c.Position).ToListAsync();
        Assert.Equal("Do zrobienia,W toku,Przegląd,Testy,Gotowe", string.Join(",", columns.Select(c => c.Name)));
        await app.New().Items.DeleteColumnAsync(id, columns[3].Id);
        await Assert.ThrowsAsync<DomainException>(() => app.New().Items.DeleteColumnAsync(id, columns[4].Id)); // jedyna „gotowe”
        await Assert.ThrowsAsync<DomainException>(() => app.New().Items.DeleteColumnAsync(id, columns[0].Id)); // zawiera karty
    }

    [Fact]
    public async Task Tryb_fazy_mozna_zmienic_tylko_przed_startem()
    {
        using var app = new TestApp();
        var id = await HybridAsync(app);
        PhaseData As(PhaseMode mode) => new("Faza", mode, 100, 10, 20, 3, false, false, null);
        var phases = await app.New().Db.Phases.OrderBy(p => p.Position).ToListAsync();
        await Assert.ThrowsAsync<DomainException>(() => app.New().Projects.UpdatePhaseAsync(phases[0].Id, As(PhaseMode.Agile)));

        await app.New().Projects.AddPhaseAsync(id, As(PhaseMode.Waterfall));
        var added = await app.New().Db.Phases.FirstAsync(p => p.Name == "Faza");
        await app.New().Projects.UpdatePhaseAsync(added.Id, As(PhaseMode.Agile));
        Assert.Equal(1, await app.New().Db.WorkItems.CountAsync(w => w.PhaseId == added.Id && w.Type == WorkItemType.AgileBlock));
        await app.New().Projects.UpdatePhaseAsync(added.Id, As(PhaseMode.Waterfall));
        Assert.Equal(0, await app.New().Db.WorkItems.CountAsync(w => w.PhaseId == added.Id));
    }

    [Fact]
    public async Task Zalacznik_mozna_dodac_pobrac_i_usunac()
    {
        using var app = new TestApp();
        var id = await HybridAsync(app);
        var item = await app.New().Db.WorkItems.FirstAsync(w => w.Number == 1);
        var file = await app.New().Files.AddAsync(id, item.Id, "..\\..\\wymagania.txt", 7, Text("treść"));
        Assert.Equal("wymagania.txt", file.FileName);
        var (_, content) = await app.New().Files.OpenAsync(file.Id);
        using (var reader = new StreamReader(content)) Assert.Equal("treść", await reader.ReadToEndAsync());

        await Assert.ThrowsAsync<DomainException>(() => app.New().Files.AddAsync(id, null, "strona.html", 5, Text("<b>x</b>")));
        await Assert.ThrowsAsync<DomainException>(() => app.New().Files.AddAsync(id, null, "duzy.pdf", AttachmentService.MaxSize + 1, Text("x")));
        await app.AsAsync(Guid.NewGuid(), () => Assert.ThrowsAsync<NotFoundException>(() => app.New().Files.OpenAsync(file.Id)));

        await app.New().Files.DeleteAsync(file.Id);
        Assert.Empty(Directory.GetFiles(app.Uploads));
    }

    [Fact]
    public async Task Usuniecie_zadania_usuwa_jego_pliki()
    {
        using var app = new TestApp();
        var id = await HybridAsync(app);
        var phase = await app.New().Db.Phases.OrderBy(p => p.Position).FirstAsync();
        var item = await app.New().Items.CreateAsync(phase.Id, WorkItemType.Task, "Tymczasowe");
        await app.New().Files.AddAsync(id, item.Id, "a.txt", 1, Text("a"));
        await app.New().Items.DeleteAsync(item.Id);
        Assert.Equal(0, await app.New().Db.Attachments.CountAsync());
        Assert.Empty(Directory.GetFiles(app.Uploads));
    }

    [Fact]
    public async Task Powiadomienia_o_przydziale_komentarzu_i_terminie()
    {
        using var app = new TestApp();
        var id = await HybridAsync(app);
        var jan = await app.AddPersonAsync(id);
        var item = await app.New().Db.WorkItems.FirstAsync(w => w.Number == 1);
        await app.New().Items.AssignAsync(item.Id, jan, 10);
        await app.New().Items.CommentAsync(item.Id, "Proszę zacząć");
        Assert.Equal(0, await app.New().Notifications.UnreadCountAsync()); // autor nie dostaje wiadomości o sobie
        await app.AsAsync(jan, async () =>
        {
            Assert.Equal(2, await app.New().Notifications.UnreadCountAsync());
            await app.New().Notifications.MarkReadAsync(null);
            Assert.Equal(0, await app.New().Notifications.UnreadCountAsync());
        });

        await app.New().Items.UpdateScheduleAsync(item.Id, new ScheduleChange(Duration: 2)); // koniec 02.02, dzień stanu 01.02
        Assert.Equal(1, await app.New().Notifications.RemindAsync());
        Assert.Equal(0, await app.New().Notifications.RemindAsync()); // bez powtórzeń
    }

    [Fact]
    public async Task Przesuniecie_projektu_powiadamia_kierownikow_jednym_wpisem()
    {
        using var app = new TestApp();
        var id = await HybridAsync(app);
        var second = await app.AddPersonAsync(id, ProjectRole.Manager, "Ewa Lis");
        await app.AddPersonAsync(id, ProjectRole.Member);
        var item = await app.New().Db.WorkItems.FirstAsync(w => w.Number == 1);
        await app.New().Items.UpdateScheduleAsync(item.Id, new ScheduleChange(Duration: 15));
        await app.New().Items.UpdateScheduleAsync(item.Id, new ScheduleChange(Duration: 20));
        var list = await app.New().Db.Notifications.ToListAsync();
        Assert.Equal(1, list.Count);
        Assert.Equal(second, list[0].UserId);
        var finish = (await app.New().Db.Projects.FirstAsync(p => p.Id == id)).ExpectedFinish!.Value;
        Assert.Contains(finish.ToString("dd.MM.yyyy"), list[0].Text);
    }

    [Fact]
    public async Task Historyjka_realizuje_wymaganie_z_innej_fazy()
    {
        using var app = new TestApp();
        await HybridAsync(app);
        var agile = await app.New().Db.Phases.FirstAsync(p => p.Mode == PhaseMode.Agile);
        var story = await app.New().Items.CreateAsync(agile.Id, WorkItemType.Story, "Logowanie", points: 5);
        await app.New().Items.LinkAsync(story.Id, 1, ItemLinkKind.Implements);
        await Assert.ThrowsAsync<DomainException>(() => app.New().Items.LinkAsync(story.Id, 1, ItemLinkKind.Relates));
        await Assert.ThrowsAsync<DomainException>(() => app.New().Items.LinkAsync(story.Id, story.Number, ItemLinkKind.Relates));
        await Assert.ThrowsAsync<DomainException>(() => app.New().Items.LinkAsync(story.Id, 999, ItemLinkKind.Relates));
        var link = await app.New().Db.ItemLinks.FirstAsync();
        await app.New().Items.UnlinkAsync(link.Id);
        Assert.Equal(0, await app.New().Db.ItemLinks.CountAsync());
    }

    [Fact]
    public async Task Nieobecnosc_zmniejsza_dostepny_czas()
    {
        using var app = new TestApp();
        await app.New().Demo.CreateAsync("DEMO");
        await app.New().Resources.AddAbsenceAsync(app.User.Id, new(2027, 2, 4), new(2027, 2, 7));
        var week = (await app.New().Reports.WorkloadAsync([app.User.Id], new(2027, 2, 1), 1)).Rows[0].Weeks[0];
        Assert.Equal(24d, week.Capacity); // 3 dni robocze po 8 h
        Assert.Equal(167, week.Percent);
        var other = await app.AddPersonAsync();
        await Assert.ThrowsAsync<ForbiddenException>(() => app.New().Resources.AddAbsenceAsync(other, new(2027, 2, 1), new(2027, 2, 1)));
    }

    [Fact]
    public async Task Anonimizacja_usuwa_nazwisko_takze_z_historii()
    {
        using var app = new TestApp();
        app.User.IsAdmin = true;
        var id = await HybridAsync(app);
        var jan = await app.AddPersonAsync(id);
        var item = await app.New().Db.WorkItems.FirstAsync(w => w.Number == 1);
        await app.AsAsync(jan, () => app.New().Items.CommentAsync(item.Id, "Komentarz Jana"));
        Assert.Contains("Komentarz Jana", Encoding.UTF8.GetString(await app.New().PersonalData.ExportAsync(jan)));

        await app.New().PersonalData.AnonymizeAsync(jan);
        var person = await app.New().Db.Users.FirstAsync(u => u.Id == jan);
        Assert.False(person.IsActive);
        Assert.Null(person.PasswordHash);
        var history = await app.New().Db.AuditEvents.ToListAsync();
        Assert.False(history.Any(h => h.ActorName.Contains("Kowal") || h.Action.Contains("Kowal")));
        await Assert.ThrowsAsync<DomainException>(() => app.New().PersonalData.AnonymizeAsync(app.User.Id));
    }

    [Fact]
    public async Task Z_kopii_zapasowej_da_sie_odtworzyc_baze_i_pliki()
    {
        using var app = new TestApp();
        var id = await HybridAsync(app);
        var file = await app.New().Files.AddAsync(id, null, "umowa.txt", 5, Text("treść"));
        var storage = new BackupStorage(Path.Combine(Path.GetTempPath(), $"hybridpm-kopie-{Guid.NewGuid():N}"), Keep: 2);
        try
        {
            string last = "";
            for (var day = 1; day <= 3; day++)
                last = await new BackupService(app.New().Db, new FileStorage(app.Uploads), storage).CreateAsync(new DateTime(2027, 2, day, 2, 0, 0));

            Assert.Equal(2, storage.All().Count); // najstarsza usunięta
            Assert.Equal(new DateTime(2027, 2, 3, 2, 0, 0), storage.Latest());
            Assert.Equal("treść", await File.ReadAllTextAsync(Path.Combine(last, "uploads", file.StoredName)));

            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={Path.Combine(last, BackupService.DatabaseFile)};Pooling=False").Options;
            using var restored = new AppDbContext(options);
            Assert.Equal("Test", (await restored.Projects.FirstAsync(p => p.Id == id)).Name);
            Assert.Equal("umowa.txt", (await restored.Attachments.FirstAsync()).FileName);
        }
        finally { if (Directory.Exists(storage.Root)) Directory.Delete(storage.Root, true); }
    }
}
