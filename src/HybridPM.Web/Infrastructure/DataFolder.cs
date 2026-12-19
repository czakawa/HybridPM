using HybridPM.Core;

namespace HybridPM.Web.Infrastructure;

/// <summary>
/// Katalog z danymi, oddzielony od programu, żeby aktualizacja nie mogła ich nadpisać.
/// W Visual Studio: App_Data. Na serwerze: C:\ProgramData\HybridPM.
/// W wersji na jeden komputer: AppData\Local\HybridPM danej osoby. Inne miejsce ustawia Storage:DataPath.
/// </summary>
public sealed record DataFolder(string Root)
{
    public string Database => Path.Combine(Root, "hybridpm.db");
    public string Uploads => Path.Combine(Root, "uploads");
    public string Keys => Path.Combine(Root, "klucze");
    public string Backups => Path.Combine(Root, "kopie");
    /// <summary>Ustawienia konkretnej instalacji: adres, port, certyfikat, kopie.</summary>
    public string Settings => Path.Combine(Root, "ustawienia.json");

    public static DataFolder Open(IConfiguration configuration, IHostEnvironment environment, AppMode mode)
    {
        var path = configuration["Storage:DataPath"];
        if (string.IsNullOrWhiteSpace(path))
            path = environment.IsDevelopment()
                ? Path.Combine(environment.ContentRootPath, "App_Data")
                : Path.Combine(Environment.GetFolderPath(mode.Local ? Environment.SpecialFolder.LocalApplicationData : Environment.SpecialFolder.CommonApplicationData), "HybridPM");
        path = Path.GetFullPath(path);
        if (IsNetwork(path))
            throw new InvalidOperationException($"Katalog danych „{path}” leży na udziale sieciowym, a baza SQLite może się tam uszkodzić. Wybierz dysk lokalny.");
        Directory.CreateDirectory(path);
        return new DataFolder(path);
    }

    private static bool IsNetwork(string path) =>
        path.StartsWith(@"\\", StringComparison.Ordinal)
        || OperatingSystem.IsWindows() && new DriveInfo(Path.GetPathRoot(path)!).DriveType == DriveType.Network;
}
