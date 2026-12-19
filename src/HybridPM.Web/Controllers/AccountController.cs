using System.Net;
using HybridPM.Core;
using HybridPM.Web.Infrastructure;
using HybridPM.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace HybridPM.Web.Controllers;

public class AccountController(UserManager<AppUser> users, SignInManager<AppUser> signIn, AppDbContext db, IServiceProvider services, AppMode mode, AuditLog audit) : AppController
{
    [AllowAnonymous]
    public async Task<IActionResult> Login(string? returnUrl)
    {
        if (!await db.Users.AnyAsync()) return RedirectToAction(nameof(Setup));
        return User.Identity?.IsAuthenticated == true ? Redirect("/") : View(new LoginModel { ReturnUrl = returnUrl });
    }

    [HttpPost, AllowAnonymous, EnableRateLimiting("login")]
    public async Task<IActionResult> Login(LoginModel model)
    {
        if (!ModelState.IsValid) return View(model);
        var result = await signIn.PasswordSignInAsync(model.Email, model.Password, isPersistent: mode.Local, lockoutOnFailure: true);
        if (result.Succeeded) return Url.IsLocalUrl(model.ReturnUrl) ? LocalRedirect(model.ReturnUrl!) : Redirect("/");
        // Jeden komunikat w każdym przypadku, żeby nie zdradzać, które konta istnieją.
        ModelState.AddModelError("", "Nieprawidłowy e-mail lub hasło albo konto jest zablokowane. Po 5 błędnych próbach trzeba odczekać 15 minut.");
        return View(model);
    }

    [HttpPost]
    public async Task<IActionResult> Logout()
    {
        await signIn.SignOutAsync();
        return RedirectToAction(nameof(Login));
    }

    /// <summary>Pierwsze uruchomienie: zakłada konto administratora. Działa tylko przy pustej bazie.</summary>
    [AllowAnonymous]
    public async Task<IActionResult> Setup() => await db.Users.AnyAsync() ? RedirectToAction(nameof(Login)) : MaySetup ? View(new SetupModel()) : View("SetupRemote");

    [HttpPost, AllowAnonymous, EnableRateLimiting("login")]
    public async Task<IActionResult> Setup(SetupModel model)
    {
        if (await db.Users.AnyAsync()) return RedirectToAction(nameof(Login));
        if (!MaySetup) return View("SetupRemote");
        if (!ModelState.IsValid) return View(model);
        var user = new AppUser { Email = model.Email.Trim(), DisplayName = model.DisplayName.Trim(), IsAdmin = true };
        if (!Check(await users.CreateAsync(user, model.Password))) return View(model);
        await signIn.SignInAsync(user, isPersistent: mode.Local);
        if (!model.WithDemo) return Redirect("/");
        HttpContext.User = await signIn.CreateUserPrincipalAsync(user); // projekt pokazowy ma właściciela już w tym żądaniu
        var id = await services.GetRequiredService<DemoSeeder>().CreateAsync("PORTAL");
        return RedirectToAction("Details", "Projects", new { id });
    }

    /// <summary>Ustawienie hasła z jednorazowego linku od administratora.</summary>
    [AllowAnonymous]
    public IActionResult SetPassword(Guid userId, string token) => View(new SetPasswordModel { UserId = userId, Token = token });

    [HttpPost, AllowAnonymous, EnableRateLimiting("login")]
    public async Task<IActionResult> SetPassword(SetPasswordModel model)
    {
        if (!ModelState.IsValid) return View(model);
        var user = await users.FindByIdAsync(model.UserId.ToString());
        if (user is null || !user.IsActive)
        {
            ModelState.AddModelError("", new PolishIdentityErrors().InvalidToken().Description);
            return View(model);
        }
        if (!Check(await users.ResetPasswordAsync(user, model.Token, model.Password))) return View(model);
        audit.Add(null, user.Id, $"Ustawiono hasło z linku: {user.DisplayName}");
        await db.SaveChangesAsync();
        TempData["Message"] = "Hasło ustawione. Możesz się zalogować.";
        return RedirectToAction(nameof(Login));
    }

    /// <summary>RODO: kopia własnych danych.</summary>
    public async Task<IActionResult> MyData([FromServices] PersonalDataService personalData, [FromServices] ICurrentUser me) =>
        File(await personalData.ExportAsync(me.Id), "application/json", "moje-dane.json");

    public IActionResult Password() => View(new ChangePasswordModel());

    [HttpPost, EnableRateLimiting("login")]
    public async Task<IActionResult> Password(ChangePasswordModel model)
    {
        if (!ModelState.IsValid) return View(model);
        var user = await users.GetUserAsync(User) ?? throw new NotFoundException();
        if (!Check(await users.ChangePasswordAsync(user, model.Current, model.Password))) return View(model);
        await signIn.RefreshSignInAsync(user);
        audit.Add(null, user.Id, $"Zmieniono hasło: {user.DisplayName}");
        await db.SaveChangesAsync();
        TempData["Message"] = "Hasło zmienione.";
        return Redirect("/");
    }

    [AllowAnonymous]
    public IActionResult Denied() => View();

    /// <summary>Konto administratora można założyć tylko na samym serwerze, żeby nie przejęła go pierwsza osoba z sieci.</summary>
    private bool MaySetup => HttpContext.Connection.RemoteIpAddress is { } ip && IPAddress.IsLoopback(ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip);

    private bool Check(IdentityResult result)
    {
        foreach (var text in result.Errors.Select(e => e.Description).Distinct()) ModelState.AddModelError("", text);
        return result.Succeeded;
    }
}
