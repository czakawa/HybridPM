using Microsoft.EntityFrameworkCore;

namespace HybridPM.Core;

public class ResourceService(AppDbContext db, AccessService access, AuditLog audit, ICurrentUser user)
{
    public async Task AllocateAsync(Guid phaseId, Guid userId, int percent)
    {
        var phase = await db.Phases.FirstOrDefaultAsync(p => p.Id == phaseId) ?? throw new NotFoundException();
        await access.RequireEditableAsync(phase.ProjectId, AccessService.Managers);
        if (phase.Mode != PhaseMode.Agile) throw new DomainException("Procentowo przydziela się osoby tylko do faz zwinnych.");
        if (percent is < 0 or > 100) throw new DomainException("Podaj od 0 do 100%.");
        if (!await db.Members.AnyAsync(m => m.ProjectId == phase.ProjectId && m.UserId == userId)) throw new DomainException("Ta osoba nie należy do zespołu projektu.");
        var current = await db.Allocations.FirstOrDefaultAsync(a => a.PhaseId == phaseId && a.UserId == userId);
        if (percent == 0) { if (current is not null) db.Allocations.Remove(current); }
        else if (current is null) db.Allocations.Add(new PhaseAllocation { PhaseId = phaseId, UserId = userId, Percent = percent });
        else current.Percent = percent;
        audit.Add(phase.ProjectId, phaseId, $"Zmieniono wymiar zaangażowania w fazie „{phase.Name}”");
        await db.SaveChangesAsync();
    }

    /// <summary>Nieobecności wpisuje sama osoba albo administrator.</summary>
    public async Task AddAbsenceAsync(Guid userId, DateOnly from, DateOnly to)
    {
        if (userId != user.Id && !user.IsAdmin) throw new ForbiddenException("Nieobecność może wpisać ta osoba albo administrator.");
        Limits.Date(from);
        Limits.Date(to);
        if (to < from) throw new DomainException("Koniec nieobecności nie może być przed początkiem.");
        db.Absences.Add(new Absence { UserId = userId, FromDate = from, ToDate = to });
        await db.SaveChangesAsync();
    }

    public async Task DeleteAbsenceAsync(Guid id)
    {
        var absence = await db.Absences.FirstOrDefaultAsync(a => a.Id == id) ?? throw new NotFoundException();
        if (absence.UserId != user.Id && !user.IsAdmin) throw new ForbiddenException();
        db.Absences.Remove(absence);
        await db.SaveChangesAsync();
    }
}
