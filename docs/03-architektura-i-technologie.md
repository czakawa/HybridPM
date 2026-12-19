# 3. Architektura i technologie

## 3.1. Decyzja

Aplikacja powstanie w **ASP.NET Core MVC (C#)** w Visual Studio, z bazą SQLite. Zastępuje to React, NestJS i PostgreSQL z pierwotnego planu.

| Kryterium | ASP.NET Core MVC | ASP.NET Core API + React | NestJS + React |
|---|---|---|---|
| Praca w Visual Studio | pełna | dwa osobne światy | słaba |
| Liczba aplikacji do napisania | jedna | dwie | dwie |
| Logowanie, role, ochrona formularzy | wbudowane | wbudowane, więcej konfiguracji | do złożenia z bibliotek |
| Płynność Gantta i tablicy | JavaScript tylko na tych ekranach | bardzo dobra | bardzo dobra |
| Ryzyko przy terminie styczniowym | najmniejsze | większe | największe |

**Koszt decyzji:** po zmianie na Gantcie przeglądarka musi zapytać serwer o nowe terminy. Skutek dla innych zadań pojawia się więc po upuszczeniu paska, a nie w trakcie przeciągania. W zamian silnik jest jeden, w C#.

## 3.2. Wzorzec MVC w aplikacji

| Część | Co zawiera | Czego tam nie ma |
|---|---|---|
| **Model** | encje, reguły, serwisy, dostęp do bazy, silnik planowania | HTML, obsługi żądań |
| **Widok** | strony Razor, modele widoku, JavaScript dla Gantta i tablicy | reguł biznesowych i zapytań do bazy |
| **Kontroler** | odbiera żądanie, sprawdza dane i uprawnienia, wywołuje serwis, wybiera widok lub JSON | obliczeń harmonogramu |

Zasada: kontrolery są krótkie, a reguły leżą w serwisach, dzięki czemu można je testować bez przeglądarki.

Zwykłe ekrany (projekty, fazy, zespół, raporty) to strony renderowane na serwerze. Gantt i tablica pobierają i zapisują dane przez akcje kontrolerów zwracające JSON.

![Architektura MVC i moduły](diagramy/02-moduly.png)

## 3.3. Budowa rozwiązania w Visual Studio

```
E:\Test
├─ HybridPM.sln
├─ src
│  ├─ HybridPM.Web        Controllers, Views, ViewModels, wwwroot
│  ├─ HybridPM.Core       encje, serwisy, DbContext, migracje
│  └─ HybridPM.Planning   CPM, prognoza, postęp (bez bazy i bez ASP.NET)
├─ tests
│  └─ HybridPM.Tests      testy jednostkowe i integracyjne
└─ docs
```

Zależności: `Web → Core → Planning`. Nigdy odwrotnie. „HybridPM” to nazwa robocza.

## 3.4. Moduły

To nadal modularny monolit. W `HybridPM.Core` każdy moduł ma własny katalog i publiczny serwis.

| Moduł | Odpowiada za | Kontrolery |
|---|---|---|
| `Identity` | konta, role systemowe | Account, Users |
| `Projects` | projekty, fazy, bramki, członkowie | Projects, Phases |
| `Work` | zadania, tablica, komentarze | Board, WorkItems |
| `Agile` | backlog, sprinty, prędkość | Backlog, Sprints |
| `Planning` | zależności, terminy, plan bazowy, prognoza | Schedule |
| `Resources` | przydziały, obciążenie | Resources |
| `Reports` | dashboard i wskaźniki | Dashboard |
| `Audit` | historia zmian | – |
| `Notifications` | powiadomienia i przypomnienia | Notifications |
| `Files` | załączniki | Files |

1. Moduł woła inny przez jego serwis, nie przez jego tabele. Wyjątkiem są odczyty w `Reports`.
2. `Work` nie zna `Planning`. Ogłasza zdarzenie w procesie, a `Planning` przelicza terminy **w tej samej transakcji**, więc tablica i Gantt nie mogą się rozjechać.
3. `HybridPM.Planning` to czyste obliczenia. Datę bieżącą dostaje jako parametr.
4. Magazyn (2.0) i infrastruktura (3.0) dojdą jako nowe katalogi modułów i nowe kontrolery.

## 3.5. Wersje i biblioteki (stan na 19.12.2026)

| Składnik | Wybór | Uzasadnienie |
|---|---|---|
| .NET | 10 LTS | wsparcie do 14.11.2028, tak samo jak nowszy .NET 11, a wersja jest od roku w użyciu |
| Visual Studio | 2026 | obsługuje .NET 10 |
| Baza danych | SQLite | jeden plik, bez instalacji i administrowania serwerem bazy; pasuje do jednego serwera w zamkniętej sieci |
| ORM | Entity Framework Core 10 | migracje z klas C# |
| Praca na serwerze | usługa Windows z własnym .NET | bez IIS, internetu i Azure |
| Logowanie | ASP.NET Core Identity | gotowe, sprawdzone rozwiązanie |
| Wygląd | Bootstrap 5 | jest w szablonie MVC, motyw jasny i ciemny |
| Gantt | DHTMLX Gantt 10 Community (MIT) | tabela i wykres obok siebie jak w MS Project |
| Tablica | SortableJS (MIT) | przeciąganie kart |
| Wykresy | Chart.js (MIT) | spalanie, prędkość, obciążenie |
| Testy | xUnit | dobrze działa w Visual Studio |

Darmowa wersja DHTMLX Gantt nie ma ścieżki krytycznej, automatycznych terminów ani zasobów; należą do płatnej wersji PRO. **Liczy je nasz silnik**, a biblioteka tylko rysuje. Algorytm jest więc częścią pracy. Pasek planu bazowego również rysuje nasz kod.

Bazę tworzą i aktualizują wersjonowane migracje EF Core.

**Ograniczenia SQLite:** w danej chwili zapisuje jedna osoba, a pozostałe zapisy czekają w kolejce. Plik bazy musi leżeć na dysku serwera, nie na udziale sieciowym. Aplikacja nie może też działać na kilku serwerach naraz. Przy zespołach, dla których powstaje wersja 1.0, powinno to wystarczyć, ale musi to potwierdzić pomiar WN-02. Gdyby nie wystarczyło, EF Core ułatwia przejście na PostgreSQL; trzeba wtedy utworzyć nowe migracje i przenieść dane.

## 3.6. Przykładowe akcje

| Żądanie | Kontroler i akcja | Odpowiedź |
|---|---|---|
| `GET /Projects/Details/{id}` | `Projects.Details` | widok |
| `GET /Schedule/Index/{projectId}` | `Schedule.Index` | widok z Ganttem |
| `GET /Schedule/Data/{projectId}` | `Schedule.Data` | JSON: zadania, zależności, zapasy, trzy warianty |
| `POST /Schedule/Edit/{id}` | `Schedule.Edit` | JSON; tabela wczytuje potem przeliczone dane |
| `POST /Board/Move` | `Board.Move` | JSON: komunikat o zmianie terminu projektu |
| `POST /Sprints/Close/{id}` | `Sprints.Close` | przekierowanie z podsumowaniem prognozy |
| `POST /Phases/Decide/{id}` | `Phases.Decide` | przekierowanie |

Błędy akcji JSON: 403 brak uprawnień, 409 ktoś zmienił dane wcześniej, 422 naruszona reguła, np. cykl.

## 3.7. Bezpieczeństwo i RODO

- Identity przechowuje skróty haseł i blokuje konto po serii błędnych prób.
- Ciasteczko logowania jest `HttpOnly`, a przy HTTPS także `Secure`. W środowisku produkcyjnym cała komunikacja idzie przez HTTPS. Zmiana stempla bezpieczeństwa kończy sesje zablokowanego konta; odstęp sprawdzania ustawimy na 1 minutę.
- Token przeciw CSRF w każdym żądaniu zmieniającym dane, także z JavaScriptu.
- Domyślnie każda strona wymaga logowania. Dostęp do projektu sprawdza wspólna polityka uprawnień.
- Brak dostępu do projektu daje 404, aby nie ujawniać jego istnienia.
- Razor koduje tekst użytkownika, a EF Core używa parametrów w zapytaniach.
- Załączniki: do 10 MB, lista dozwolonych typów bez HTML i SVG, zgodność zawartości z rozszerzeniem, losowe nazwy na dysku, zawsze pobierane, nigdy otwierane jako strona.
- Wyniki przeglądu i pozostałe ryzyka: [dokument 10](10-bezpieczenstwo.md).
- Osoba może pobrać kopię swoich danych, a administrator może je usunąć.
- Dane osobowe: nazwa, e-mail, wymiar pracy i daty nieobecności bez podawania przyczyny.

## 3.8. Rejestr decyzji

| Nr | Decyzja | Odrzucona alternatywa | Stan |
|---|---|---|---|
| D1 | Tryb metodyki w fazie | tryb całego projektu | propozycja |
| D2 | Faza zwinna jako jeden węzeł sieci | każda historyjka na Gantcie | propozycja |
| D3 | Modularny monolit | mikroserwisy | propozycja |
| D4 | **ASP.NET Core MVC, Visual Studio** | React + NestJS | **przyjęta 19.12.2026** |
| D5 | Własny silnik CPM w C# | płatna biblioteka Gantt | propozycja |
| D6 | Przeliczanie w transakcji zmiany | kolejka w tle | propozycja |
| D7 | Logowanie przez Identity | własne sesje | propozycja |
| D8 | Magazyn w 2.0, infrastruktura w 3.0 | wszystko w 1.0 | **przyjęta 19.12.2026** |
| D10 | **SQLite** jako baza wersji 1.0 | PostgreSQL z pierwotnego planu | **przyjęta 19.12.2026** |
| D11 | Usługa Windows na jednym serwerze | IIS, Azure, program na każdym komputerze | propozycja |
| D12 | Wersja na jeden komputer to ten sam program z parametrem `--lokalnie` | osobna aplikacja okienkowa | **wymagana 19.12.2026**, sposób: propozycja |
| D9 | MS Project i Trello jako wzorce działania | własny układ od zera | **przyjęta 19.12.2026** |

## Źródła

Dostęp 19.12.2026.

- .NET 10 i 11, daty wsparcia: https://milanjovanovic.tech/blog/dotnet-11-release-date-support
- SQLite a dyski sieciowe: https://sqlite.org/useovernet.html
- ASP.NET Core jako usługa Windows: https://learn.microsoft.com/aspnet/core/host-and-deploy/windows-service
- DHTMLX Gantt, porównanie wersji: https://docs.dhtmlx.com/gantt/desktop__editions_comparison.html
- Licencje SortableJS, Chart.js, Bootstrap i DHTMLX Gantt: rejestr npm
