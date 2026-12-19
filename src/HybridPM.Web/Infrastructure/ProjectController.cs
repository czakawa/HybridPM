using HybridPM.Core;
using HybridPM.Web.ViewModels;

namespace HybridPM.Web.Infrastructure;

/// <summary>Strony wewnątrz projektu: sprawdzają dostęp i przygotowują menu.</summary>
public abstract class ProjectController(AppDbContext db, AccessService access) : AppController
{
    protected AppDbContext Db => db;
    protected AccessService Access => access;

    protected async Task<(ProjectGraph Graph, ProjectNav Nav)> OpenAsync(Guid projectId, string tab)
    {
        var role = await access.RequireAsync(projectId, AccessService.Everyone);
        var graph = await ProjectGraph.LoadAsync(db, projectId);
        var nav = new ProjectNav(projectId, graph.Project.Code, graph.Project.Name, role, graph.Project.Status);
        ViewData["Nav"] = nav;
        ViewData["Tab"] = tab;
        return (graph, nav);
    }
}
