using System.Security.Claims;
using HybridPM.Core;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace HybridPM.Web.Infrastructure;

public class CurrentUser(IHttpContextAccessor http) : ICurrentUser
{
    private ClaimsPrincipal? Principal => http.HttpContext?.User;
    public Guid Id => Guid.TryParse(Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty;
    public string Name => Principal?.FindFirstValue(AppClaimsFactory.NameClaim) ?? "System";
    public bool IsAdmin => Principal?.HasClaim(AppClaimsFactory.AdminClaim, "true") == true;
}

public class AppClaimsFactory(UserManager<AppUser> users, IOptions<IdentityOptions> options) : UserClaimsPrincipalFactory<AppUser>(users, options)
{
    public const string NameClaim = "display_name";
    public const string AdminClaim = "is_admin";

    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(AppUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        identity.AddClaim(new Claim(NameClaim, user.DisplayName));
        if (user.IsAdmin) identity.AddClaim(new Claim(AdminClaim, "true"));
        return identity;
    }
}

/// <summary>Nie wpuszcza kont zablokowanych przez administratora.</summary>
public class AppSignInManager(UserManager<AppUser> users, IHttpContextAccessor http, IUserClaimsPrincipalFactory<AppUser> factory,
    IOptions<IdentityOptions> options, ILogger<SignInManager<AppUser>> logger, IAuthenticationSchemeProvider schemes, IUserConfirmation<AppUser> confirmation,
    AuditLog audit, AppDbContext db)
    : SignInManager<AppUser>(users, http, factory, options, logger, schemes, confirmation)
{
    public override async Task<bool> CanSignInAsync(AppUser user) => user.IsActive && await base.CanSignInAsync(user);

    /// <summary>
    /// Odmowa trwa tak samo długo, czy konto istnieje, czy nie, więc z czasu odpowiedzi nie da się odczytać listy kont.
    /// Logowania i nieudane próby trafiają do dziennika.
    /// </summary>
    public override async Task<SignInResult> PasswordSignInAsync(string userName, string password, bool isPersistent, bool lockoutOnFailure)
    {
        var user = await UserManager.FindByNameAsync(userName);
        var result = user is null ? SignInResult.Failed : await PasswordSignInAsync(user, password, isPersistent, lockoutOnFailure);
        if (user is null || result.IsNotAllowed || result.IsLockedOut) UserManager.PasswordHasher.HashPassword(new AppUser(), password);
        if (user is null) return result; // nie zapisujemy wpisanego adresu, bo bywa nim omyłkowo hasło
        audit.Add(null, user.Id, $"{(result.Succeeded ? "Zalogowano" : result.IsLockedOut ? "Odrzucono logowanie, konto chwilowo zablokowane" : "Nieudane logowanie")}: {user.DisplayName}");
        await db.SaveChangesAsync();
        return result;
    }
}

public class PolishIdentityErrors : IdentityErrorDescriber
{
    private static IdentityError E(string code, string text) => new() { Code = code, Description = text };
    public override IdentityError DefaultError() => E(nameof(DefaultError), "Wystąpił nieznany błąd.");
    public override IdentityError InvalidToken() => E(nameof(InvalidToken), "Link wygasł albo został już użyty. Poproś administratora o nowy.");
    public override IdentityError PasswordMismatch() => E(nameof(PasswordMismatch), "Obecne hasło jest nieprawidłowe.");
    public override IdentityError InvalidEmail(string? email) => E(nameof(InvalidEmail), "Adres e-mail jest nieprawidłowy.");
    public override IdentityError InvalidUserName(string? name) => E(nameof(InvalidUserName), "Adres e-mail zawiera niedozwolone znaki.");
    public override IdentityError DuplicateEmail(string email) => E(nameof(DuplicateEmail), "Konto z tym adresem już istnieje.");
    public override IdentityError DuplicateUserName(string name) => E(nameof(DuplicateUserName), "Konto z tym adresem już istnieje.");
    public override IdentityError PasswordTooShort(int length) => E(nameof(PasswordTooShort), $"Hasło musi mieć co najmniej {length} znaków.");
    public override IdentityError PasswordRequiresDigit() => E(nameof(PasswordRequiresDigit), "Hasło musi zawierać cyfrę.");
    public override IdentityError PasswordRequiresLower() => E(nameof(PasswordRequiresLower), "Hasło musi zawierać małą literę.");
    public override IdentityError PasswordRequiresUniqueChars(int n) => E(nameof(PasswordRequiresUniqueChars), $"Hasło musi zawierać co najmniej {n} różnych znaków.");
}
