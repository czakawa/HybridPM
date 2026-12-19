using HybridPM.Core;
using HybridPM.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace HybridPM.Web.Controllers;

public class FilesController(AttachmentService files) : AppController
{
    [HttpPost, RequestSizeLimit(3 * AttachmentService.MaxSize)]
    public async Task<IActionResult> Add(Guid id, Guid? itemId, IFormFile? file)
    {
        if (file is null) throw new DomainException("Wybierz plik.");
        await using var content = file.OpenReadStream();
        await files.AddAsync(id, itemId, file.FileName, file.Length, content);
        return Done("Dodano plik.", "Details", new { id }, "Projects");
    }

    /// <summary>Plik zawsze jest pobierany, nigdy otwierany w przeglądarce jako strona.</summary>
    public async Task<IActionResult> Get(Guid id)
    {
        var (name, content) = await files.OpenAsync(id);
        return File(content, "application/octet-stream", name);
    }

    [HttpPost]
    public async Task<IActionResult> Delete(Guid id, Guid projectId)
    {
        await files.DeleteAsync(id);
        return Done("Usunięto plik.", "Details", new { id = projectId }, "Projects");
    }
}
