using System.Text.Json;
using HybridPM.Core;
using HybridPM.Web.Infrastructure;
using HybridPM.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HybridPM.Web.Controllers;

/// <summary>Rejestr ryzyk z macierzą prawdopodobieństwa i wpływu oraz wykresem kosztu ryzyk.</summary>
public class RisksController(AppDbContext db, AccessService access, CostService costs) : ProjectController(db, access)
{
    public async Task<IActionResult> Index(Guid id, Guid? edit)
    {
        await OpenAsync(id, "risks");
        var r = await costs.ReportAsync(id);
        var active = r.Risks.Where(x => x.IsActive && x.Exposure > 0).OrderByDescending(x => x.Exposure).Take(12);
        var chart = new
        {
            risks = active.Select(x => new { label = $"R{x.Number} {(x.Title.Length > 40 ? x.Title[..40] + "…" : x.Title)}", exposure = x.Exposure, impact = x.CostImpact ?? 0, level = x.Level }),
            planned = r.Planned, reserve = r.Reserve, budget = r.Budget
        };
        var members = await Db.Members.AsNoTracking().Include(m => m.User).Where(m => m.ProjectId == id).ToListAsync();
        return View(new RisksPage(r, [.. members.OrderBy(m => m.User.DisplayName)], edit is null ? null : r.Risks.FirstOrDefault(x => x.Id == edit),
            JsonSerializer.Serialize(chart, new JsonSerializerOptions(JsonSerializerDefaults.Web))));
    }

    [HttpPost]
    public async Task<IActionResult> Save(Guid id, Guid? riskId, string title, string? description, Guid? phaseId, int probability, int impact, decimal? costImpact, string? response, Guid? ownerId, RiskStatus status)
    {
        EnsureValid();
        var risk = await costs.SaveRiskAsync(id, riskId, new RiskData(title, description, phaseId, probability, impact, costImpact, response, ownerId, status));
        return Done(riskId is null ? $"Zgłoszono ryzyko R{risk.Number}." : $"Zapisano ryzyko R{risk.Number}.", nameof(Index), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> Delete(Guid id, Guid riskId)
    {
        await costs.DeleteRiskAsync(riskId);
        return Done("Usunięto ryzyko.", nameof(Index), new { id });
    }
}
