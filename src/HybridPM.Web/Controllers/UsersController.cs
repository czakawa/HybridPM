using HybridPM.Core;
using HybridPM.Web.Infrastructure;
using HybridPM.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HybridPM.Web.Controllers;

[Authorize(Policy = "Admin")]
public class UsersController(UserManager<AppUser> users, AppDbContext db, AuditLog audit, ICurrentUser current, PersonalDataService personalData) : AppController
{
    public async Task<IActionResult> Index() => View(new UsersPage(
        await db.Users.Where(u => u.AnonymizedAt == null).OrderBy(u => u.DisplayName).ToListAsync(),
        await db.DaysOff.OrderBy(d => d.Day).ToListAsync(), current.Id));

    public IActionResult Create() => View("Edit", new UserModel());

    [HttpPost]
    public async Task<IActionResult> Create(UserModel model)
    {
        if (!ModelState.IsValid) return View("Edit", model);
        var user = new AppUser { Email = model.Email.Trim(), DisplayName = model.DisplayName.Trim(), HoursPerDay = model.HoursPerDay, IsAdmin = model.IsAdmin };
        var result = await users.CreateAsync(user);
        if (!result.Succeeded)
        {
            foreach (var text in result.Errors.Select(e => e.Description).Distinct()) ModelState.AddModelError("", text);
            return View("Edit", model);
        }
        audit.Add(null, user.Id, $"Utworzono konto: {user.DisplayName}");
        await db.SaveChangesAsync();
        return await Link(user.Id);
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var u = await FindAsync(id);
        return View(new UserModel { DisplayName = u.DisplayName, Email = u.Email, HoursPerDay = u.HoursPerDay, IsAdmin = u.IsAdmin });
    }

    [HttpPost]
    public async Task<IActionResult> Edit(Guid id, UserModel model)
    {
        if (!ModelState.IsValid) return View(model);
        var user = await FindAsync(id);
        if (user.Id == current.Id && !model.IsAdmin) ModelState.AddModelError(nameof(model.IsAdmin), "Nie możesz odebrać uprawnień administratora samemu sobie.");
        var email = users.NormalizeEmail(model.Email.Trim());
        if (await db.Users.AnyAsync(u => u.NormalizedEmail == email && u.Id != id)) ModelState.AddModelError(nameof(model.Email), "Konto z tym adresem już istnieje.");
        if (!ModelState.IsValid) return View(model);
        var adminChanged = user.IsAdmin != model.IsAdmin;
        (user.DisplayName, user.Email, user.HoursPerDay, user.IsAdmin) = (model.DisplayName.Trim(), model.Email.Trim(), model.HoursPerDay, model.IsAdmin);
        await users.UpdateNormalizedEmailAsync(user);
        await users.UpdateNormalizedUserNameAsync(user);
        if (adminChanged) await users.UpdateSecurityStampAsync(user); // wymusza odświeżenie uprawnień w trwających sesjach
        audit.Add(null, id, $"Zmieniono konto: {user.DisplayName}");
        await db.SaveChangesAsync();
        return Done("Zapisano zmiany.", nameof(Index));
    }

    /// <summary>Jednorazowy link do ustawienia hasła; administrator przekazuje go osobie samodzielnie.</summary>
    [HttpPost]
    public async Task<IActionResult> Link(Guid id)
    {
        var user = await FindAsync(id);
        if (!user.IsActive) throw new DomainException("Konto jest zablokowane.");
        var token = await users.GeneratePasswordResetTokenAsync(user);
        audit.Add(null, id, $"Wygenerowano link do hasła: {user.DisplayName}");
        await db.SaveChangesAsync();
        ViewData["Link"] = Url.Action("SetPassword", "Account", new { userId = user.Id, token }, Request.Scheme);
        return View("Link", user);
    }

    [HttpPost]
    public async Task<IActionResult> Toggle(Guid id)
    {
        if (id == current.Id) throw new DomainException("Nie możesz zablokować własnego konta.");
        var user = await FindAsync(id);
        user.IsActive = !user.IsActive;
        await users.UpdateSecurityStampAsync(user);
        audit.Add(null, id, user.IsActive ? $"Odblokowano konto: {user.DisplayName}" : $"Zablokowano konto: {user.DisplayName}");
        await db.SaveChangesAsync();
        return Done(user.IsActive ? "Konto odblokowane." : "Konto zablokowane.", nameof(Index));
    }

    /// <summary>RODO: usuwa dane osoby, a historia projektów zachowuje pseudonim.</summary>
    [HttpPost]
    public async Task<IActionResult> Anonymize(Guid id)
    {
        await personalData.AnonymizeAsync(id);
        return Done("Dane osoby zostały usunięte.", nameof(Index));
    }

    /// <summary>RODO: kopia danych osoby.</summary>
    public async Task<IActionResult> Export(Guid id) => File(await personalData.ExportAsync(id), "application/json", "dane-osoby.json");

    [HttpPost]
    public async Task<IActionResult> AddDayOff(DateOnly day, string name)
    {
        EnsureValid();
        if (await db.DaysOff.AnyAsync(d => d.Day == day)) throw new DomainException("Ten dzień jest już na liście.");
        db.DaysOff.Add(new CompanyDayOff { Day = Limits.Date(day)!.Value, Name = string.IsNullOrWhiteSpace(name) ? "Dzień wolny" : name.Trim() });
        await db.SaveChangesAsync();
        return Done("Dodano dzień wolny. Projekty uwzględnią go przy najbliższym przeliczeniu.", nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> DeleteDayOff(Guid id)
    {
        var day = await db.DaysOff.FirstOrDefaultAsync(d => d.Id == id) ?? throw new NotFoundException();
        db.DaysOff.Remove(day);
        await db.SaveChangesAsync();
        return Done("Usunięto dzień wolny.", nameof(Index));
    }

    /// <summary>Dziennik zdarzeń spoza projektów: logowania, konta, hasła.</summary>
    public async Task<IActionResult> Log(int page = 1)
    {
        page = Math.Clamp(page, 1, 100_000);
        var events = await db.AuditEvents.AsNoTracking().Where(a => a.ProjectId == null).OrderByDescending(a => a.At).Skip((page - 1) * 50).Take(51).ToListAsync();
        return View(new HistoryPage([.. events.Take(50)], page, events.Count > 50));
    }

    private async Task<AppUser> FindAsync(Guid id) => await db.Users.FirstOrDefaultAsync(u => u.Id == id && u.AnonymizedAt == null) ?? throw new NotFoundException();
}
