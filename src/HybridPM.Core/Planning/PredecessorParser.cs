using System.Text.RegularExpressions;
using HybridPM.Planning;

namespace HybridPM.Core;

public readonly record struct PredecessorRef(int Number, DependencyType Type, int Lag);

/// <summary>
/// Czyta i zapisuje poprzedników w notacji znanej z MS Project, np. „3FS+2; 5”.
/// Przyjmuje też polskie skróty ZR, RR, ZZ, RZ.
/// </summary>
public static partial class PredecessorParser
{
    private static readonly Dictionary<string, DependencyType> Types = new(StringComparer.OrdinalIgnoreCase)
    {
        ["FS"] = DependencyType.FS, ["SS"] = DependencyType.SS, ["FF"] = DependencyType.FF, ["SF"] = DependencyType.SF,
        ["ZR"] = DependencyType.FS, ["RR"] = DependencyType.SS, ["ZZ"] = DependencyType.FF, ["RZ"] = DependencyType.SF
    };

    [GeneratedRegex(@"^(\d{1,6})\s*(FS|SS|FF|SF|ZR|RR|ZZ|RZ)?\s*([+-]\s*\d{1,3})?\s*d?$", RegexOptions.IgnoreCase)]
    private static partial Regex Pattern();

    public static List<PredecessorRef> Parse(string? text)
    {
        var result = new List<PredecessorRef>();
        foreach (var part in (text ?? "").Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var match = Pattern().Match(part);
            if (!match.Success) throw new DomainException($"Nie rozumiem zapisu „{part}”. Przykład: 3FS+2; 5");
            var type = match.Groups[2].Success ? Types[match.Groups[2].Value] : DependencyType.FS;
            var lag = match.Groups[3].Success ? int.Parse(match.Groups[3].Value.Replace(" ", "")) : 0;
            result.Add(new PredecessorRef(int.Parse(match.Groups[1].Value), type, lag));
        }
        if (result.GroupBy(r => r.Number).Any(g => g.Count() > 1))
            throw new DomainException("To samo zadanie podano jako poprzednika więcej niż raz.");
        return result;
    }

    public static string Format(int number, DependencyType type, int lag)
    {
        var suffix = lag == 0 ? "" : lag > 0 ? $"+{lag}" : lag.ToString();
        return type == DependencyType.FS && lag == 0 ? number.ToString() : $"{number}{type}{suffix}";
    }
}
