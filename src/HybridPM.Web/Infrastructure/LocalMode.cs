using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace HybridPM.Web.Infrastructure;

/// <summary>Sposób uruchomienia: wspólny serwer albo jeden komputer (parametr --lokalnie).</summary>
public sealed record AppMode(bool Local);

/// <summary>
/// Wersja na jeden komputer: strona dostępna tylko z niego, otwierana sama po starcie.
/// Drugie kliknięcie ikony otwiera okno działającej już aplikacji, zamiast uruchamiać ją ponownie.
/// </summary>
public sealed class LocalMode : IDisposable
{
    public const string Switch = "--lokalnie";
    private const int FirstPort = 5210, LastPort = 5229; // zapas, gdy port zajmuje inny program lub inna osoba na tym komputerze

    private readonly FileStream _lock;
    public string Url { get; }

    private LocalMode(FileStream file, string url) => (_lock, Url) = (file, url);

    /// <summary>Zwraca null, gdy aplikacja już działa na tych danych.</summary>
    public static LocalMode? TryStart(DataFolder data)
    {
        var addressFile = Path.Combine(data.Root, "adres.txt");
        FileStream file;
        try { file = new FileStream(Path.Combine(data.Root, "dziala.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException)
        {
            if (File.Exists(addressFile)) OpenWindow(File.ReadAllText(addressFile));
            return null;
        }
        var url = $"http://localhost:{FreePort()}";
        File.WriteAllText(addressFile, url);
        return new LocalMode(file, url);
    }

    /// <summary>Błąd startu zostaje na ekranie, a nie znika razem z oknem.</summary>
    public static void KeepErrorsVisible() => AppDomain.CurrentDomain.UnhandledException += (_, e) =>
    {
        Console.WriteLine();
        Console.WriteLine("Nie udało się uruchomić HybridPM: " + (e.ExceptionObject as Exception)?.Message);
        Console.WriteLine("Naciśnij Enter, aby zamknąć.");
        Console.ReadLine();
    };

    public void Announce()
    {
        try { Console.Title = "HybridPM"; } catch (IOException) { } // brak okna konsoli
        Console.WriteLine($"HybridPM działa: {Url}");
        Console.WriteLine("Zamknij to okno, aby zakończyć pracę aplikacji.");
        OpenWindow(Url);
    }

    private static void OpenWindow(string url)
    {
        if (!OperatingSystem.IsWindows()) return;
        // Przeglądarka nie może dziedziczyć katalogu programu, bo blokowałaby jego aktualizację.
        var folder = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        // Edge w trybie aplikacji wygląda jak zwykły program. Gdy go nie ma, otwiera się domyślna przeglądarka.
        try { Process.Start(new ProcessStartInfo("msedge.exe", $"--app={url}") { UseShellExecute = true, WorkingDirectory = folder }); }
        catch (Win32Exception) { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true, WorkingDirectory = folder }); }
    }

    private static int FreePort()
    {
        for (var port = FirstPort; port <= LastPort; port++)
        {
            try
            {
                using var listener = new TcpListener(IPAddress.Loopback, port);
                listener.Start();
                return port;
            }
            catch (SocketException) { }
        }
        throw new InvalidOperationException($"Porty {FirstPort}–{LastPort} są zajęte przez inne programy.");
    }

    public void Dispose() => _lock.Dispose();
}
