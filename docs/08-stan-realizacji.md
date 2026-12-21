# 8. Stan realizacji i testy

Stan na 19.12.2026. Tabela jest podstawą rozdziału 7 i trzeba ją aktualizować po każdej zmianie.

## 8.1. Wyniki testów

| Data | Środowisko | Zakres | Wynik |
|---|---|---|---|
| 19.12.2026 | **Visual Studio 2026, Windows, EF Core 10, SQLite** | 36 testów: 21 silnika, 15 przepływów | **36 zaliczonych**, 4,6 s |
| 19.12.2026 | **Visual Studio 2026, Windows, EF Core 10, SQLite** | 46 testów, po dodaniu załączników, powiadomień, powiązań i danych osobowych | **46 zaliczonych**, 5,9 s |
| 19.12.2026 | **Visual Studio 2026, Windows, EF Core 10, SQLite** | 68 testów, po dodaniu kopii zapasowej i zabezpieczeń | **68 zaliczonych**, 7,6 s |

Wszystkie trzy wyniki można zacytować w pracy.

![Eksplorator testów, 68 testów](wyniki/2026-12-19-testy-sqlite-68.png)

Scenariusze oznaczone niżej jako „przeglądarka” wykonano w środowisku roboczym bez prawdziwej bazy. Przed zacytowaniem trzeba je powtórzyć w aplikacji uruchomionej z Visual Studio.

Testy obejmują odtworzenie kopii i poprawki z [dokumentu 10](10-bezpieczenstwo.md). Nie obejmują migracji, usługi Windows, instalatorów ani wersji na jeden komputer. To trzeba sprawdzić ręcznie.

## 8.2. Wymagania

Stan: **zrobione** oznacza kod sprawdzony w opisany wyżej sposób.

| Wymaganie | Stan | Sprawdzenie |
|---|---|---|
| WF-01 konto i link do hasła | zrobione | przeglądarka, w tym drugie użycie linku |
| WF-02 logowanie, blokada | zrobione | przeglądarka, w tym wygaszenie sesji po blokadzie |
| WF-03 anonimizacja | zrobione | test automatyczny i przeglądarka |
| WF-04, WF-05 role i uprawnienia | zrobione | test automatyczny i przeglądarka |
| WF-06, WF-07 projekt i szablony | zrobione | test automatyczny i przeglądarka |
| WF-08 tryb fazy | zrobione | test automatyczny |
| WF-09, WF-10 bramki | zrobione | test automatyczny i przeglądarka |
| WF-11 załączniki | zrobione | test automatyczny i przeglądarka |
| WF-12 kolumny | zrobione | test automatyczny |
| WF-13 przenoszenie kart | zrobione | przeglądarka |
| WF-14 limit WIP | zrobione | test automatyczny |
| WF-15 karta | zrobione | przeglądarka |
| WF-16 wyszukiwanie | zrobione, bez testu | – |
| WF-17 historia | zrobione | przeglądarka |
| WF-18 powiązanie z wymaganiem | zrobione | test automatyczny i przeglądarka |
| WF-19 – WF-22 backlog i sprinty | zrobione | test automatyczny i przeglądarka |
| WF-23 spalanie i prędkość | zrobione | przeglądarka |
| WF-24 hierarchia zadań | zrobione | test automatyczny |
| WF-25, WF-26 zależności i ścieżka krytyczna | zrobione | testy automatyczne, w tym 200 losowych sieci |
| WF-27, WF-42, WF-43 Gantt, tabela, skróty | zrobione; rysowania strzałek myszą nie sprawdzono | przeglądarka |
| WF-28 plan bazowy | zrobione | przeglądarka |
| WF-29 – WF-31 blok zwinny, przeliczanie, warianty | zrobione | test automatyczny i przeglądarka |
| WF-32 wspólny postęp | zrobione | test automatyczny |
| WF-33 zgodność tablicy i Gantta | zrobione | test automatyczny |
| WF-34 – WF-36 dostępność i obciążenie | zrobione | test automatyczny |
| WF-37 dashboard | zrobione | przeglądarka |
| WF-38 filtry raportów | częściowo: filtr projektu i okresu w obciążeniu | – |
| WF-39 powiadomienia | zrobione | test automatyczny i przeglądarka |
| WF-40 eksport CSV | zrobione | przeglądarka |
| WF-41 szybkie dodanie karty | zrobione, bez testu | – |

Z wymagań niefunkcjonalnych zrobiony jest eksport i usuwanie danych osoby (WN-10) oraz automatyczna kopia zapasowa (WN-09, próba odtworzenia na serwerze do wykonania). Wydajność, dostępność i zgodność z ASVS nie były jeszcze mierzone.

## 8.3. Następne kroki

1. Powtórzyć scenariusze z przeglądarki na SQLite.
2. Zbudować paczkę i przejść plan testów z [dokumentu 9](09-wdrozenie.md).
3. Odtworzyć przykład w MS Project i OpenProject, porównać terminy.
4. Zmierzyć wydajność na serwerze firmy.
5. Krótkie badanie z użytkownikami.
6. Uzupełnić filtry raportów (WF-38).

## 8.4. Uzupełnienie po konsultacji z przełożonym (21.12.2026)

Wstępna opinia przełożonego w firmie wskazała trzy braki. Wszystkie dodano do aplikacji jako wersję 1.1.

| Uwaga | Rozwiązanie | Sprawdzenie |
| --- | --- | --- |
| Wykres kosztów i ryzyk | Strona **Kosztorys**: koszty w fazach (poniesione, planowane, rezerwa) i krzywa kosztów narastająco na tle budżetu. Strona **Ryzyka**: rejestr z oceną P × W (1–5), macierz 5 × 5, wykres rezerwy (EMV = koszt skutków × prawdopodobieństwo) | test automatyczny, przeglądarka, axe-core: 0 naruszeń w obu motywach |
| Tabela przedmiotów potrzebnych do realizacji i kosztorys np. szafy sterowniczej | **Katalog części** (cennik wspólny dla projektów, import z Excela) i **zestawy** (BOM), np. „Szafa sterownicza 400 V”: 14 pozycji, 13 665 zł w projekcie pokazowym | testy automatyczne |
| Naliczanie kosztów do projektu w danym etapie | Każdy koszt należy do fazy, a opcjonalnie do kroku harmonogramu, np. „Montaż szafy”; zestaw dodaje wszystkie części do kroku jednym kliknięciem. Cena jest kopiowana w chwili dodania; koszt oznacza się jako poniesiony z datą | testy automatyczne, przeglądarka |
| Opis, z czego powstaje ścieżka krytyczna, i lista kroków na niej | Pod Gantem tabela **Kroki na ścieżce krytycznej** z przyczyną (krytyczny poprzednik, ograniczenie daty, prognoza fazy zwinnej) i lista kroków prawie krytycznych (zapas 1–3 dni). Opis metody w instrukcji dla początkujących, rozdział „Ścieżka krytyczna” | przeglądarka |

Testy automatyczne: 10 nowych w `CostTests.cs` (zestaw w kroku, zachowanie ceny, krzywa kosztów, usunięcie kroku, walidacja, rezerwa na ryzyko, uprawnienia ról, import cennika, usuwanie pozycji katalogu, projekt pokazowy). Wynik w środowisku autora: 77 z 78; jedyny niezaliczony test wymaga prawdziwego pliku SQLite i przechodzi w Visual Studio. Wynik w Visual Studio do uzupełnienia.

Zmiana modelu danych wymaga nowej migracji: `Add-Migration KosztyRyzyka -Project HybridPM.Core -StartupProject HybridPM.Web`. Istniejąca baza zostanie zaktualizowana z zachowaniem danych, po automatycznej kopii zapasowej.
