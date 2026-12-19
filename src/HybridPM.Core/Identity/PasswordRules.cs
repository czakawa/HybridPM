using Microsoft.AspNetCore.Identity;

namespace HybridPM.Core;

/// <summary>Odrzuca hasła, które atakujący sprawdza najpierw: popularne słowa z dopiskami oraz imię, nazwisko lub e-mail osoby.</summary>
public class PasswordRules : IPasswordValidator<AppUser>
{
    private static readonly HashSet<string> Common = new(StringComparer.Ordinal)
    {
        "haslo", "hasło", "mojehaslo", "tajnehaslo", "password", "passwort", "passw", "pass", "qwerty", "qwertyuiop", "qwertz", "asdfghjkl", "asdf", "zxcvbnm", "zaq", "zaqwsx", "qaz", "qazwsx",
        "admin", "administrator", "root", "user", "uzytkownik", "login", "test", "testtest", "welcome", "witaj", "letmein", "iloveyou", "kochamcie", "kocham",
        "polska", "warszawa", "krakow", "poznan", "misiek", "kasia", "monika", "marcin", "dragon", "monkey", "football", "pilka", "legia", "lech",
        "styczen", "luty", "marzec", "kwiecien", "maj", "czerwiec", "lipiec", "sierpien", "wrzesien", "pazdziernik", "listopad", "grudzien",
        "wiosna", "lato", "jesien", "zima", "hybridpm", "projekt", "firma", "komputer", "abc", "abcd", "abcdef", "abcdefgh", ""
    };

    public Task<IdentityResult> ValidateAsync(UserManager<AppUser> manager, AppUser user, string? password)
    {
        var problem = Problem(password ?? "", user);
        return Task.FromResult(problem is null ? IdentityResult.Success : IdentityResult.Failed(new IdentityError { Code = "WeakPassword", Description = problem }));
    }

    public static string? Problem(string password, AppUser user)
    {
        if (password.Length > 128) return "Hasło może mieć najwyżej 128 znaków.";
        var lower = password.ToLowerInvariant();
        // „Haslo12345!” to nadal słowo „haslo”.
        if (Common.Contains(string.Concat(lower.Where(char.IsLetter)))) return "To hasło łatwo odgadnąć. Użyj kilku niepowiązanych słów.";
        var personal = user.DisplayName.Split(' ', '-').Append(user.Email.Split('@')[0]);
        return personal.Any(p => p.Length >= 4 && lower.Contains(p.ToLowerInvariant()))
            ? "Hasło nie może zawierać imienia, nazwiska ani adresu e-mail." : null;
    }
}
