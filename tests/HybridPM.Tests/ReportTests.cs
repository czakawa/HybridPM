using HybridPM.Core;
using Microsoft.EntityFrameworkCore;

namespace HybridPM.Tests;

/// <summary>Raport projektu i faz do PDF: liczby zgodne z aplikacją i wyjaśnienia słowami.</summary>
public class ReportTests
{
    [Fact]
    public async Task Raport_projektu_wyjasnia_termin_postep_koszty_i_ryzyka()
    {
        using var app = new TestApp();
        var id = await app.New().Demo.CreateAsync("DEMO");
        var r = await app.New().ProjectReports.BuildAsync(id);

        Assert.False(r.SinglePhase);
        Assert.Equal(3, r.Phases.Count);
        Assert.Equal("Plan zatwierdzony", r.BaselineName);
        var text = string.Join(" ", r.Notes).Replace('\u00a0', ' ').Replace('\u202f', ' ');
        Assert.Contains("Oczekiwany koniec projektu to 10.06.2027", text);
        Assert.Contains("później niż w planie bazowym (12.05.2027)", text);
        Assert.Contains("Termin końcowy 31.05.2027 zostanie przekroczony", text);
        Assert.Contains("mieści się w budżecie", text);
        Assert.Contains("R1", text);
        Assert.Contains("Ścieżka krytyczna ma 4 kroki", text);
        Assert.Equal("Wdrożenie", r.Critical.Single(x => x.Item.Number == 7).Item.Title);
        Assert.Contains("po #6 Testy akceptacyjne (FS)", r.Critical.Single(x => x.Item.Number == 7).Why);
    }

    [Fact]
    public async Task Raport_fazy_zawiera_tylko_ja_i_tlumaczy_prognoze_sprintow_oraz_bramke()
    {
        using var app = new TestApp();
        var id = await app.New().Demo.CreateAsync("DEMO");
        var phases = await app.New().Db.Phases.Where(p => p.ProjectId == id).OrderBy(p => p.Position).ToListAsync();

        var build = await app.New().ProjectReports.BuildAsync(id, phases[1].Id);
        var phase = Assert.Single(build.Phases);
        Assert.True(build.SinglePhase);
        Assert.Equal(2, phase.Sprints.Count);
        var text = string.Join(" ", phase.Notes).Replace('\u00a0', ' ').Replace('\u202f', ' ');
        Assert.Contains("Po 1 zamkniętym sprincie średnia prędkość to 22 pkt", text);
        Assert.Contains("Do końca fazy potrzeba około", text);
        Assert.Contains("72 000,00 zł", text);

        var analysis = Assert.Single((await app.New().ProjectReports.BuildAsync(id, phases[0].Id)).Phases);
        Assert.Contains(analysis.Notes, n => n.Contains("Bramka odbioru: przyjęta"));
        Assert.Equal(2, analysis.Phase.Gate!.Criteria.Count);
        Assert.Contains(analysis.Notes, n => n.Contains("Zadań: 3, zakończonych: 3"));
    }

    [Fact]
    public async Task Raportu_nie_dostanie_osoba_spoza_projektu_ani_dla_obcej_fazy()
    {
        using var app = new TestApp();
        var id = await app.New().Demo.CreateAsync("DEMO");
        await Assert.ThrowsAsync<NotFoundException>(() => app.New().ProjectReports.BuildAsync(id, Guid.NewGuid()));
        var outsider = await app.AddPersonAsync();
        await app.AsAsync(outsider, () => Assert.ThrowsAsync<NotFoundException>(() => app.New().ProjectReports.BuildAsync(id)));
    }
}
