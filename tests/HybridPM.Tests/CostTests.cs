using HybridPM.Core;
using Microsoft.EntityFrameworkCore;

namespace HybridPM.Tests;

/// <summary>Katalog części, zestawy, kosztorys w fazach i krokach oraz rejestr ryzyk.</summary>
public class CostTests
{
    private static ProjectData Data(string code = "TST", decimal? budget = 50_000) => new(code, "Test", null, new(2027, 2, 1), null, new(2027, 2, 1), Priority.Normal, budget);

    private static async Task<(Guid Project, WorkItem Step)> ProjectAsync(TestApp app, string title = "Wdrożenie")
    {
        var id = await app.New().Projects.CreateAsync(Data(), ProjectTemplate.Hybrid);
        var step = await app.New().Db.WorkItems.FirstAsync(w => w.ProjectId == id && w.Title == title);
        return (id, step);
    }

    /// <summary>Zestaw z przykładu promotora: szafa sterownicza, której części trafiają do kroku montażu.</summary>
    private static async Task<CatalogKit> CabinetAsync(TestApp app)
    {
        var s = app.New();
        var box = await s.Catalog.SaveItemAsync(null, new("OBU-1", "Obudowa 800×600", "Szafy", CostKind.Material, "szt.", 1450m, null));
        var plc = await app.New().Catalog.SaveItemAsync(null, new("PLC-1", "Sterownik PLC", "Automatyka", CostKind.Material, "szt.", 3200m, null));
        var wire = await app.New().Catalog.SaveItemAsync(null, new("PRZ-1", "Przewód 1,5 mm²", "Osprzęt", CostKind.Material, "m", 1.9m, null));
        var kit = await app.New().Catalog.SaveKitAsync(null, "Szafa sterownicza", null);
        await app.New().Catalog.AddKitLineAsync(kit.Id, box.Id, 1);
        await app.New().Catalog.AddKitLineAsync(kit.Id, plc.Id, 1);
        await app.New().Catalog.AddKitLineAsync(kit.Id, wire.Id, 150);
        return kit;
    }

    [Fact]
    public async Task Zestaw_szafy_dodany_do_kroku_nalicza_wszystkie_czesci_w_jego_fazie()
    {
        using var app = new TestApp();
        var (id, step) = await ProjectAsync(app);
        var kit = await CabinetAsync(app);

        var added = await app.New().Costs.AddKitAsync(id, null, step.Id, kit.Id, 2, "Szafy S1 i S2");

        Assert.Equal(3, added);
        var r = await app.New().Costs.ReportAsync(id);
        // (1450 + 3200 + 150 × 1,90) × 2 = 9870
        Assert.Equal(9_870m, r.Planned);
        Assert.All(r.Lines, l => { Assert.Equal(step.Id, l.WorkItemId); Assert.Equal(step.PhaseId, l.PhaseId); Assert.Equal("Szafy S1 i S2", l.Group); });
        Assert.Equal(300m, r.Lines.Single(l => l.Code == "PRZ-1").Quantity);
        Assert.Equal(9_870m, r.Phases.Single(p => p.Phase.Id == step.PhaseId).Planned);
        Assert.Equal(0m, r.Phases.Where(p => p.Phase.Id != step.PhaseId).Sum(p => p.Planned));
    }

    [Fact]
    public async Task Kosztorys_zachowuje_cene_z_dnia_dodania_az_do_aktualizacji_cen()
    {
        using var app = new TestApp();
        var (id, step) = await ProjectAsync(app);
        var plc = await app.New().Catalog.SaveItemAsync(null, new("PLC-1", "Sterownik PLC", null, CostKind.Material, "szt.", 3200m, null));
        var bought = await app.New().Costs.AddFromCatalogAsync(id, null, step.Id, plc.Id, 1);
        await app.New().Costs.AddFromCatalogAsync(id, null, step.Id, plc.Id, 1);
        await app.New().Costs.SetIncurredAsync(bought.Id, new(2027, 3, 1));

        await app.New().Catalog.SaveItemAsync(plc.Id, new("PLC-1", "Sterownik PLC", null, CostKind.Material, "szt.", 3500m, null));
        Assert.Equal(6_400m, (await app.New().Costs.ReportAsync(id)).Planned);

        Assert.Equal(1, await app.New().Costs.RefreshPricesAsync(id));
        var r = await app.New().Costs.ReportAsync(id);
        Assert.Equal(6_700m, r.Planned); // poniesiony koszt zostaje po starej cenie
        Assert.Equal(3_200m, r.Incurred);
    }

    [Fact]
    public async Task Krzywa_kosztow_liczy_plan_od_poczatku_kroku_a_poniesione_od_daty_zakupu()
    {
        using var app = new TestApp();
        var (id, step) = await ProjectAsync(app);
        var analysis = await app.New().Db.WorkItems.FirstAsync(w => w.ProjectId == id && w.Title == "Analiza wymagań");
        var a = await app.New().Costs.AddLineAsync(id, new CostLine(null, analysis.Id, CostKind.Labor, null, "Analityk", "h", 80, 150));
        await app.New().Costs.AddLineAsync(id, new CostLine(null, step.Id, CostKind.Service, null, "Uruchomienie u klienta", "kpl", 1, 5_000));
        await app.New().Costs.SetIncurredAsync(a.Id, new(2027, 2, 10));

        var r = await app.New().Costs.ReportAsync(id);
        var start = (await app.New().Db.WorkItems.FirstAsync(w => w.Id == step.Id)).PlannedStart!.Value;
        Assert.Equal(new DateOnly(2027, 2, 1), r.Curve[0].Day);
        Assert.Equal(12_000m, r.Curve[0].Planned);
        Assert.Equal(0m, r.Curve[0].Incurred);
        Assert.Contains(r.Curve, c => c.Day == new DateOnly(2027, 2, 10) && c.Incurred == 12_000m);
        Assert.Equal(start, r.Curve[^1].Day);
        Assert.Equal(17_000m, r.Curve[^1].Planned);
        Assert.Equal(50_000m - 17_000m, r.Margin);
    }

    [Fact]
    public async Task Usuniecie_kroku_zostawia_jego_koszty_w_fazie()
    {
        using var app = new TestApp();
        var (id, step) = await ProjectAsync(app);
        await app.New().Costs.AddLineAsync(id, new CostLine(null, step.Id, CostKind.Material, null, "Kabel", "m", 10, 2));
        await app.New().Items.DeleteAsync(step.Id);

        var line = Assert.Single((await app.New().Costs.ReportAsync(id)).Lines);
        Assert.Null(line.WorkItemId);
        Assert.Equal(step.PhaseId, line.PhaseId);
    }

    [Fact]
    public async Task Kosztorys_odrzuca_bledne_ilosci_i_kroki_z_innego_projektu()
    {
        using var app = new TestApp();
        var (id, step) = await ProjectAsync(app);
        var other = await app.New().Projects.CreateAsync(Data("INN"), ProjectTemplate.Hybrid);
        var foreign = await app.New().Db.WorkItems.FirstAsync(w => w.ProjectId == other && w.Title == "Wdrożenie");
        var foreignPhase = await app.New().Db.Phases.FirstAsync(p => p.ProjectId == other);

        await Assert.ThrowsAsync<DomainException>(() => app.New().Costs.AddLineAsync(id, new CostLine(null, step.Id, CostKind.Other, null, "X", "szt.", 0, 10)));
        await Assert.ThrowsAsync<DomainException>(() => app.New().Costs.AddLineAsync(id, new CostLine(null, step.Id, CostKind.Other, null, "X", "szt.", 1, -5)));
        await Assert.ThrowsAsync<DomainException>(() => app.New().Costs.AddLineAsync(id, new CostLine(null, foreign.Id, CostKind.Other, null, "X", "szt.", 1, 10)));
        await Assert.ThrowsAsync<DomainException>(() => app.New().Costs.AddLineAsync(id, new CostLine(foreignPhase.Id, null, CostKind.Other, null, "X", "szt.", 1, 10)));
        Assert.Empty((await app.New().Costs.ReportAsync(id)).Lines);
    }

    [Fact]
    public async Task Rezerwa_na_ryzyko_to_koszt_skutkow_razy_prawdopodobienstwo_aktywnych_ryzyk()
    {
        using var app = new TestApp();
        var (id, _) = await ProjectAsync(app);
        var s = app.New();
        var r1 = await s.Costs.SaveRiskAsync(id, null, new RiskData("Opóźniona dostawa PLC", null, null, 4, 3, 20_000, null, null, RiskStatus.Open));
        await app.New().Costs.SaveRiskAsync(id, null, new RiskData("Awaria serwera", null, null, 1, 2, 3_000, null, null, RiskStatus.Closed));

        var r = await app.New().Costs.ReportAsync(id);
        Assert.Equal(1, r1.Number);
        Assert.Equal(2, r.Risks.Max(x => x.Number));
        Assert.Equal(14_000m, r.Reserve); // 70% × 20 000; zamknięte nie wchodzi
        Assert.Equal(12, r.Risks.First().Score);
        Assert.Equal(50_000m - 14_000m, r.Margin);
        await Assert.ThrowsAsync<DomainException>(() => app.New().Costs.SaveRiskAsync(id, null, new RiskData("Zła skala", null, null, 6, 1, null, null, null, RiskStatus.Open)));
    }

    [Fact]
    public async Task Ryzyko_zglasza_czlonek_zespolu_a_koszty_i_usuwanie_zostaja_kierownikowi()
    {
        using var app = new TestApp();
        var (id, step) = await ProjectAsync(app);
        var member = await app.AddPersonAsync(id, ProjectRole.Member);
        var viewer = await app.AddPersonAsync(id, ProjectRole.Viewer, "Ola Obserwator");
        Risk? risk = null;

        await app.AsAsync(member, async () =>
        {
            risk = await app.New().Costs.SaveRiskAsync(id, null, new RiskData("Brak części", null, null, 3, 3, 1_000, null, member, RiskStatus.Open));
            await Assert.ThrowsAsync<ForbiddenException>(() => app.New().Costs.DeleteRiskAsync(risk.Id));
            await Assert.ThrowsAsync<ForbiddenException>(() => app.New().Costs.AddLineAsync(id, new CostLine(null, step.Id, CostKind.Other, null, "X", "szt.", 1, 1)));
            await Assert.ThrowsAsync<ForbiddenException>(() => app.New().Catalog.SaveItemAsync(null, new("A", "A", null, CostKind.Material, "szt.", 1, null)));
            Assert.Single((await app.New().Costs.ReportAsync(id)).Risks);
        });
        await app.AsAsync(viewer, () => Assert.ThrowsAsync<ForbiddenException>(() => app.New().Costs.SaveRiskAsync(id, null, new RiskData("X", null, null, 1, 1, null, null, null, RiskStatus.Open))));
        var outsider = await app.AddPersonAsync();
        await app.AsAsync(outsider, () => Assert.ThrowsAsync<NotFoundException>(() => app.New().Costs.ReportAsync(id)));
        await Assert.ThrowsAsync<DomainException>(() => app.New().Costs.SaveRiskAsync(id, null, new RiskData("X", null, null, 1, 1, null, null, outsider, RiskStatus.Open)));
        await app.New().Costs.DeleteRiskAsync(risk!.Id);
    }

    [Fact]
    public async Task Cennik_wklejony_z_Excela_dodaje_i_aktualizuje_pozycje()
    {
        using var app = new TestApp();
        await ProjectAsync(app); // użytkownik testowy zostaje kierownikiem, więc może zmieniać katalog
        await app.New().Catalog.SaveItemAsync(null, new("STY-4", "Stycznik", null, CostKind.Material, "szt.", 100m, null));

        var result = await app.New().Catalog.ImportAsync(
            "Indeks\tNazwa\tJm\tCena\tKategoria\tDostawca\n" +
            "STY-4\tStycznik 4 kW\tszt.\t142,50\tAparatura\tSiemens\n" +
            "OBU-1\tObudowa\tszt.\t1 450,00 zł\tSzafy\n" +
            "KAB;Kabel 3x1,5;m;\"2,30\"\n" +
            "ZLY\tBez ceny\tszt.\tdużo");

        Assert.Equal(2, result.Added);
        Assert.Equal(1, result.Updated);
        Assert.Contains("Wiersz 5", Assert.Single(result.Errors));
        var items = await app.New().Catalog.ItemsAsync();
        Assert.Equal(142.50m, items.Single(i => i.Code == "STY-4").UnitPrice);
        Assert.Equal("Siemens", items.Single(i => i.Code == "STY-4").Supplier);
        Assert.Equal(1_450m, items.Single(i => i.Code == "OBU-1").UnitPrice);
        Assert.Equal(2.30m, items.Single(i => i.Code == "KAB").UnitPrice);
        Assert.Equal(1_234.56m, CatalogService.ParsePrice("1.234,56"));
        Assert.Equal(1_234.56m, CatalogService.ParsePrice("1,234.56"));
    }

    [Fact]
    public async Task Czesci_uzytej_w_zestawie_nie_mozna_usunac_ale_kosztorys_zachowuje_kopie()
    {
        using var app = new TestApp();
        var (id, step) = await ProjectAsync(app);
        var kit = await CabinetAsync(app);
        var plc = (await app.New().Catalog.ItemsAsync()).Single(i => i.Code == "PLC-1");
        await app.New().Costs.AddFromCatalogAsync(id, null, step.Id, plc.Id, 1);

        await Assert.ThrowsAsync<DomainException>(() => app.New().Catalog.DeleteItemAsync(plc.Id));
        await app.New().Catalog.DeleteKitAsync(kit.Id);
        await app.New().Catalog.DeleteItemAsync(plc.Id);

        var line = Assert.Single((await app.New().Costs.ReportAsync(id)).Lines);
        Assert.Null(line.CatalogItemId);
        Assert.Equal("Sterownik PLC", line.Name);
        Assert.Equal(3_200m, line.Amount);
    }

    [Fact]
    public async Task Projekt_pokazowy_ma_kosztorys_ryzyka_i_zestaw_szafy_sterowniczej()
    {
        using var app = new TestApp();
        var id = await app.New().Demo.CreateAsync("DEMO");
        var r = await app.New().Costs.ReportAsync(id);
        Assert.True(r.Planned > r.Incurred && r.Incurred > 0);
        Assert.True(r.Reserve > 0);
        Assert.True(r.Margin > 0);
        var kit = Assert.Single(await app.New().Catalog.KitsAsync());
        Assert.Equal("Szafa sterownicza 400 V", kit.Name);
        Assert.True(kit.Lines.Count >= 10);
    }
}
