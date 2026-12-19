using Microsoft.EntityFrameworkCore;

namespace HybridPM.Core;

/// <summary>Jedno miejsce decydujące, kto co może zrobić w projekcie.</summary>
public class AccessService(AppDbContext db, ICurrentUser user)
{
    public static readonly ProjectRole[] Everyone = [ProjectRole.Manager, ProjectRole.ProductOwner, ProjectRole.Member, ProjectRole.Viewer];
    public static readonly ProjectRole[] Contributors = [ProjectRole.Manager, ProjectRole.ProductOwner, ProjectRole.Member];
    public static readonly ProjectRole[] BacklogOwners = [ProjectRole.Manager, ProjectRole.ProductOwner];
    public static readonly ProjectRole[] Managers = [ProjectRole.Manager];

    public async Task<ProjectRole?> RoleAsync(Guid projectId)
    {
        var member = await db.Members.AsNoTracking().FirstOrDefaultAsync(m => m.ProjectId == projectId && m.UserId == user.Id);
        return member?.Role;
    }

    /// <summary>Zgłasza 404 osobom spoza projektu, a 403 osobom o zbyt niskiej roli.</summary>
    public async Task<ProjectRole> RequireAsync(Guid projectId, ProjectRole[] allowed)
    {
        var role = await RoleAsync(projectId) ?? throw new NotFoundException("Nie znaleziono projektu.");
        if (!allowed.Contains(role)) throw new ForbiddenException();
        return role;
    }

    /// <summary>Jak wyżej, a dodatkowo odrzuca zmiany w projekcie zakończonym lub zarchiwizowanym.</summary>
    public async Task<Project> RequireEditableAsync(Guid projectId, ProjectRole[] allowed)
    {
        await RequireAsync(projectId, allowed);
        var project = await db.Projects.FirstOrDefaultAsync(p => p.Id == projectId) ?? throw new NotFoundException();
        if (project.Status is ProjectStatus.Archived or ProjectStatus.Completed)
            throw new DomainException("Projekt jest zamknięty. Przywróć go, aby wprowadzać zmiany.");
        return project;
    }
}
