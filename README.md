# Hybrydowe zarządzanie projektami informatycznymi

Praca inżynierska: **„Projekt i implementacja aplikacji webowej wspierającej hybrydowe zarządzanie projektami informatycznymi w metodykach zwinnej i kaskadowej”**

Aplikacja (nazwa robocza HybridPM) łączy harmonogram w stylu MS Project z tablicą w stylu Trello. Każda faza projektu jest kaskadowa albo zwinna, a tempo sprintów samo zmienia terminy dalszych prac.

Technologia: ASP.NET Core MVC (.NET 10), C#, Entity Framework Core, Visual Studio 2026.

## Uruchomienie

1. Otwórz `HybridPM.sln` w Visual Studio 2026.
2. Poczekaj, aż Visual Studio pobierze pakiety NuGet (potrzebny internet). Postęp widać na dole okna.
3. W Eksploratorze rozwiązań kliknij prawym przyciskiem `HybridPM.Web` i wybierz **Ustaw jako projekt startowy**.
4. Naciśnij **F5**. Jeśli pojawi się pytanie o certyfikat SSL dla localhost, wybierz **Tak**.
5. W przeglądarce załóż konto administratora. Zostaw zaznaczone „Utwórz projekt pokazowy”.

**Przed pierwszym F5** utwórz migrację. Otwórz **Narzędzia → Menedżer pakietów NuGet → Konsola menedżera pakietów** i wpisz:

```
Add-Migration Start -Project HybridPM.Core -StartupProject HybridPM.Web
```

Migracja to zapisany w kodzie opis tabel. Dzięki niej nowa wersja aplikacji zmienia bazę klienta bez utraty danych. Po każdej zmianie klas danych dodaj następną, np. `Add-Migration NowePole` z tymi samymi parametrami. Istniejących migracji nie zmieniaj i nie usuwaj.

Baza SQLite i dodane pliki leżą w `src/HybridPM.Web/App_Data`. Aby zacząć od nowa, zatrzymaj aplikację i usuń ten folder.

**Gdy Visual Studio zatrzyma się na `DomainException`:** to nie awaria. Tak aplikacja zgłasza naruszoną regułę, np. „Najpierw zamknij trwający sprint”, i po wznowieniu pokazuje ją użytkownikowi. Naciśnij F5, aby kontynuować. Aby Visual Studio się na tym nie zatrzymywało, w okienku wyjątku rozwiń **Ustawienia wyjątków** i odznacz przerywanie dla tego typu. Można też uruchamiać aplikację bez debugowania: **Ctrl+F5**.

**Testy:** menu Test → Uruchom wszystkie testy.

## Co pokazać na obronie

1. Projekt „Portal klienta” → Harmonogram. Oczekiwany koniec to 10.06.2027, plan bazowy 12.05.2027.
2. Tablica: przeciągnij ostatnią kartę z „Przegląd” do „Gotowe”.
3. Backlog i sprinty → Zamknij sprint. Koniec projektu zmienia się na 26.05.2027.
4. Harmonogram: testy, wdrożenie i odbiór przesunęły się same.

## Wersja na serwer i na jeden komputer

1. W Visual Studio otwórz **Widok → Terminal** i wpisz:

```
powershell -ExecutionPolicy Bypass -File wdrozenie\zbuduj-paczke.ps1
```

2. W folderze `wydania` powstaną dwa pliki:

| Plik | Dla kogo | Instrukcja w paczce |
|---|---|---|
| `HybridPM-1.0.0-lokalna.zip` | jedna osoba, jeden komputer, bez praw administratora | `CZYTAJ.txt` |
| `HybridPM-1.0.0-serwer.zip` | zespół w sieci firmowej | `INSTRUKCJA.txt` |

Obie wersje to ten sam program. Wersję lokalną włącza parametr `--lokalnie`.

Opis rozwiązania i plan testów w firmie: [Wdrożenie](docs/09-wdrozenie.md). Przed każdym nowym wydaniem podnieś `Version` w `HybridPM.Web.csproj`.

## Struktura

| Katalog | Zawartość |
|---|---|
| `src/HybridPM.Web` | kontrolery, widoki, JavaScript |
| `src/HybridPM.Core` | model: encje, serwisy, dostęp do bazy |
| `src/HybridPM.Planning` | silnik: ścieżka krytyczna, prognoza, postęp |
| `tests/HybridPM.Tests` | testy silnika i serwisów |
| `wdrozenie` | budowanie paczki, skrypty instalacyjne, instrukcja dla administratora |
| `docs` | dokumentacja pracy |

## Dokumenty

1. [Analiza i wymagania](docs/01-analiza-i-wymagania.md)
2. [Model hybrydowy](docs/02-model-hybrydowy.md) – główny wkład pracy
3. [Architektura i technologie](docs/03-architektura-i-technologie.md)
4. [Model danych](docs/04-model-danych.md)
5. [Diagramy UML](docs/05-diagramy-uml.md)
6. [Harmonogram i ryzyka](docs/06-harmonogram.md)
7. [Bibliografia](docs/07-bibliografia.md)
8. [Stan realizacji i testy](docs/08-stan-realizacji.md)
9. [Wdrożenie: serwer i jeden komputer](docs/09-wdrozenie.md)
10. [Przegląd bezpieczeństwa](docs/10-bezpieczenstwo.md)
11. [Wymagania uczelni](docs/11-wymagania-uczelni.md)

## Wersje

**1.0** projekty hybrydowe (praca inżynierska) · **2.0** magazyn · **3.0** infrastruktura
