using HybridPM.Planning;

namespace HybridPM.Tests;

/// <summary>Przykład sprawdzający z dokumentu docs/02-model-hybrydowy.md.</summary>
public class PlanningEngineTests
{
    private static readonly Dictionary<string, Guid> Ids = "ABCDEFGM".ToDictionary(c => c.ToString(), _ => Guid.NewGuid());
    private static readonly WorkCalendar Calendar = new(new DateOnly(2027, 2, 1));

    private static NetworkSchedule Example(int agileDays)
    {
        NetworkTask T(string id, int days) => new(Ids[id], days);
        NetworkLink L(string from, string to, DependencyType type = DependencyType.FS, int lag = 0) => new(Ids[from], Ids[to], type, lag);
        return CpmScheduler.Calculate(
            [T("M", 0), T("G", 3), T("F", 10), T("E", 15), T("D", agileDays), T("C", 5), T("B", 8), T("A", 10)],
            [L("A", "B"), L("B", "C", DependencyType.SS, 3), L("B", "D"), L("C", "D"), L("D", "E", DependencyType.FF, 2),
             L("D", "F"), L("E", "G"), L("F", "G"), L("G", "M")]);
    }

    [Theory]
    [InlineData("A", 0, 10, 0)]
    [InlineData("B", 10, 18, 0)]
    [InlineData("C", 13, 18, 0)]
    [InlineData("D", 18, 58, 0)]
    [InlineData("E", 45, 60, 8)]
    [InlineData("F", 58, 68, 0)]
    [InlineData("G", 68, 71, 0)]
    [InlineData("M", 71, 71, 0)]
    public void Plan_bazowy_zgadza_sie_z_dokumentem(string id, int start, int finish, int totalFloat)
    {
        var task = Example(40).Tasks[Ids[id]];
        Assert.Equal(start, task.EarlyStart);
        Assert.Equal(finish, task.EarlyFinish);
        Assert.Equal(totalFloat, task.TotalFloat);
        Assert.Equal(totalFloat == 0, task.IsCritical);
    }

    [Theory]
    [InlineData(40, 12, 5)]
    [InlineData(50, 26, 5)]
    [InlineData(60, 10, 6)]
    public void Data_odbioru_zalezy_od_czasu_fazy_zwinnej(int agileDays, int day, int month)
    {
        var finish = Example(agileDays).ProjectFinish;
        Assert.Equal(new DateOnly(2027, month, day), Calendar.ToDate(finish - 1));
    }

    [Fact]
    public void Prognoza_po_dwoch_sprintach()
    {
        var f = AgileForecaster.Forecast(new AgilePhaseData(72, [22, 26], 30, 3, 10));
        Assert.Equal(24d, f.Velocity);
        Assert.Equal(3, f.ExpectedSprints);
        Assert.Equal(3, f.OptimisticSprints);
        Assert.Equal(4, f.PessimisticSprints);
    }

    [Fact]
    public void Prognoza_przed_pierwszym_sprintem_uzywa_predkosci_zalozonej()
    {
        var f = AgileForecaster.Forecast(new AgilePhaseData(120, [], 30, 3, 10));
        Assert.Equal(4, f.ExpectedSprints);
        Assert.Equal(4, f.PessimisticSprints);
    }

    [Fact]
    public void Prognoza_uzywa_tylko_ostatnich_sprintow()
    {
        var f = AgileForecaster.Forecast(new AgilePhaseData(60, [100, 20, 20, 20], 30, 3, 10));
        Assert.Equal(20d, f.Velocity);
    }

    [Fact]
    public void Zerowa_predkosc_nie_daje_prognozy()
    {
        Assert.Null(AgileForecaster.Forecast(new AgilePhaseData(10, [0], 30, 3, 10)).ExpectedSprints);
        Assert.Equal(0, AgileForecaster.Forecast(new AgilePhaseData(0, [0], 30, 3, 10)).ExpectedSprints);
    }

    [Fact]
    public void Cykl_jest_odrzucany()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid();
        var e = Assert.Throws<CycleException>(() => CpmScheduler.Calculate(
            [new(a, 1), new(b, 1), new(c, 1)], [new(a, b), new(b, c), new(c, a)]));
        Assert.Equal(3, e.Tasks.Count);
    }

    [Fact]
    public void Typ_SF_i_wyprzedzenie()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid();
        var s = CpmScheduler.Calculate([new(a, 5, NotBefore: 10), new(b, 4), new(c, 3)],
            [new(a, b, DependencyType.SF, 1), new(a, c, DependencyType.FS, -2)]);
        Assert.Equal(7, s.Tasks[b].EarlyStart);   // początek a (10) + 1 - czas b (4)
        Assert.Equal(13, s.Tasks[c].EarlyStart);  // koniec a (15) - 2
    }

    [Fact]
    public void Rzeczywiste_daty_maja_pierwszenstwo()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid();
        var s = CpmScheduler.Calculate([new(a, 5, ActualStart: 0, ActualFinish: 8), new(b, 2)], [new(a, b)]);
        Assert.Equal(8, s.Tasks[b].EarlyStart);
        Assert.False(s.Tasks[a].IsCritical);
        Assert.True(s.Tasks[b].IsCritical);
    }

    /// <summary>Losowe sieci: każde ograniczenie musi być spełnione, a zapas nieujemny.</summary>
    [Fact]
    public void Losowe_sieci_spelniaja_wszystkie_ograniczenia()
    {
        var random = new Random(2027);
        for (var run = 0; run < 200; run++)
        {
            var tasks = Enumerable.Range(0, 30).Select(_ => new NetworkTask(Guid.NewGuid(), random.Next(0, 12))).ToList();
            var links = new List<NetworkLink>();
            for (var i = 0; i < 45; i++)
            {
                int x = random.Next(0, 29), y = random.Next(x + 1, 30);
                links.Add(new(tasks[x].Id, tasks[y].Id, (DependencyType)random.Next(4), random.Next(-2, 4)));
            }
            var s = CpmScheduler.Calculate(tasks, links);
            foreach (var l in links)
            {
                var (p, n) = (s.Tasks[l.From], s.Tasks[l.To]);
                Assert.True(Holds(l, p.EarlyStart, p.EarlyFinish, n.EarlyStart, n.EarlyFinish));
                Assert.True(Holds(l, p.LateStart, p.LateFinish, n.LateStart, n.LateFinish));
            }
            Assert.True(s.Tasks.Values.All(t => t.TotalFloat >= 0));
            Assert.Contains(s.Tasks.Values, t => t.IsCritical);
        }

        static bool Holds(NetworkLink l, int ps, int pf, int ns, int nf) => l.Type switch
        {
            DependencyType.FS => ns >= pf + l.Lag,
            DependencyType.SS => ns >= ps + l.Lag,
            DependencyType.FF => nf >= pf + l.Lag,
            _ => nf >= ps + l.Lag
        };
    }

    [Fact]
    public void Postep_wspolny_dla_obu_metodyk()
    {
        var project = ProgressCalculator.Project([(240, 1), (960, ProgressCalculator.Agile(48, 120)), (240, 0)]);
        Assert.Equal(0.433, project, 3);
        Assert.Equal(0.25, ProgressCalculator.Waterfall([(30, 0), (10, 100)]), 3);
    }

    [Fact]
    public void Kalendarz_pomija_swieta_i_weekendy()
    {
        Assert.Equal(new DateOnly(2027, 3, 28), PolishHolidays.Easter(2027));
        Assert.False(Calendar.IsWorkday(new DateOnly(2027, 5, 27))); // Boże Ciało
        Assert.Equal(new DateOnly(2027, 3, 30), Calendar.NextWorkday(new DateOnly(2027, 3, 27)));
        Assert.Equal(10, Calendar.StartOffset(new DateOnly(2027, 2, 15)));
        Assert.Equal(new DateOnly(2027, 3, 10), Calendar.EndOfPeriod(new DateOnly(2027, 2, 25), 10));
    }
}
