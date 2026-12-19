# 2. Model hybrydowy

To główny wkład inżynierski pracy i podstawa rozdziałów 3, 4 i 6.

## 2.1. Zasady

1. **Metodyka jest cechą fazy, nie projektu.** Projekt jest kaskadowy, zwinny albo hybrydowy zależnie od trybów swoich faz. System wylicza to, zamiast zapisywać osobno.
2. **Faza zwinna jest jednym węzłem sieci.** System tworzy dla niej „blok zwinny”, czyli element, którego czasu nie da się wpisać ręcznie. Dzięki temu zależności, Gantt i plan bazowy działają tak samo dla obu metodyk.
3. **Punktów nie przelicza się na godziny.** Czas fazy zwinnej wynika z prędkości, a postęp z udziału wykonanych punktów.
4. **Jedno źródło danych.** Tablica i Gantt to dwa widoki tych samych rekordów.
5. **Bramka łączy oba światy.** Także faza zwinna kończy się formalnym odbiorem.

| Pojęcie | Faza kaskadowa | Faza zwinna |
|---|---|---|
| Jednostka pracy | zadanie, kamień milowy | epik, historyjka, błąd |
| Oszacowanie | dni i roboczogodziny | punkty |
| Rytm | zależności między zadaniami | sprinty o stałej długości |
| Termin | wynik metody CPM | wynik prognozy z prędkości |
| Zmiana zakresu | widoczna wobec planu bazowego | zmiana backlogu przesuwa prognozę |
| Przydział osób | godziny w zadaniu | procent etatu w fazie |

## 2.2. Algorytm 1: harmonogram (CPM)

Dni robocze numerujemy od 0. `ES` i `EF` to najwcześniejszy początek i koniec, `LS` i `LF` najpóźniejszy, `d` czas trwania, `z` opóźnienie (ujemne oznacza wyprzedzenie), przy czym `EF = ES + d`.

| Typ | Przejście w przód (i → j) | Przejście wstecz |
|---|---|---|
| FS | `ES_j ≥ EF_i + z` | `LF_i ≤ LS_j − z` |
| SS | `ES_j ≥ ES_i + z` | `LF_i ≤ LS_j − z + d_i` |
| FF | `ES_j ≥ EF_i + z − d_j` | `LF_i ≤ LF_j − z` |
| SF | `ES_j ≥ ES_i + z − d_j` | `LF_i ≤ LF_j − z + d_i` |

1. Uporządkuj sieć topologicznie; jeśli się nie da, zwróć zadania tworzące cykl.
2. W przód: `ES` to największe z ograniczeń, nie mniej niż 0 i nie mniej niż data „nie wcześniej niż”.
3. Koniec projektu to największe `EF`.
4. Wstecz: `LF` to najmniejsze z ograniczeń, nie więcej niż koniec projektu.
5. Zapas całkowity to `LS − ES`. Zadania z zapasem 0 są krytyczne.
6. Numery dni zamień na daty według kalendarza.

Złożoność wynosi O(V + E), gdzie V to liczba zadań, a E zależności.

**W trakcie realizacji** dniem odniesienia jest „Data stanu” projektu, tak jak w MS Project, a gdy jest pusta, dzień dzisiejszy. Zadania zakończone zachowują rzeczywiste daty. Zadanie rozpoczęte ma czas pozostały `⌈d · (1 − postęp)⌉`, liczony od dnia aktualizacji. Praca niewykonana nie może wypaść w przeszłości.

## 2.3. Algorytm 2: prognoza fazy zwinnej

Dane: `R` – punkty pozostałe w backlogu, `L` – długość sprintu w dniach roboczych, `k` – okno prędkości (domyślnie 3), `V₀` – prędkość założona.

- `V` = średnia z ostatnich `k` zamkniętych sprintów; przed pierwszym zamknięciem `V = V₀`.
- Pozostałe sprinty: `N = ⌈R / V⌉`.
- Czas bloku = dni zamkniętych sprintów + `N · L`.
- Wariant optymistyczny używa największej, a pesymistyczny najmniejszej prędkości z okna. Przed pierwszym zamknięciem wszystkie trzy są równe.

Algorytm 1 uruchamia się dla każdego wariantu, co daje trzy terminy projektu.

| Sytuacja | Zachowanie |
|---|---|
| Element bez punktów | nie wchodzi do `R`, system pokazuje ostrzeżenie z liczbą takich elementów |
| `V = 0` | brak prognozy i komunikat, termin nie jest zgadywany |
| `R = 0` | blok kończy się wraz z ostatnim sprintem |
| Trwa sprint | `N` liczy się od jego początku, więc `R` obejmuje też punkty już wykonane w tym sprincie |
| Brak oszacowanego backlogu | czas bloku pozostaje taki jak w szablonie, z ostrzeżeniem |

**Ograniczenie do opisania w pracy:** zakres z trzech sprintów to prosta heurystyka, a nie przedział ufności. Metoda Monte Carlo może być kierunkiem rozwoju.

## 2.4. Algorytm 3: wspólny postęp

- Faza kaskadowa: `P = Σ(godziny · postęp) / Σ godziny`.
- Faza zwinna: `P = punkty wykonane / wszystkie punkty`.
- Projekt: `P = Σ(W · P_fazy) / Σ W`, gdzie `W` to planowana pracochłonność fazy w godzinach.

Pracochłonność służy tu tylko jako waga fazy. Dodanie historyjek może obniżyć procent i jest to poprawne, dlatego interfejs pokazuje obok zmianę zakresu.

## 2.5. Synchronizacja tablicy i Gantta

| Zdarzenie | Skutek |
|---|---|
| Karta kaskadowa trafia do kategorii „w toku” | zapis rzeczywistego początku |
| Karta kaskadowa trafia do kategorii „gotowe” | postęp 100% i rzeczywisty koniec |
| Postęp 100% wpisany na Gantcie | karta przechodzi do pierwszej kolumny „gotowe” |
| Cofnięcie z „gotowe” | usunięcie daty końca, postęp do ponownego podania |
| Historyjka trafia do „gotowe” lub z niej wraca | zmiana `R` i nowa prognoza |
| Zmiana daty zadania na Gantcie | nowe ograniczenie „nie wcześniej niż” i przeliczenie sieci |

## 2.6. Przykład sprawdzający

Dane są wymyślone na potrzeby testu. Projekt zaczyna się 01.02.2027, `L = 10`, `V₀ = 30`, backlog ma 120 punktów. Dni wolne w tym okresie: 29.03, 03.05 i 27.05.

| Zadanie | Tryb | Dni | Poprzednicy |
|---|---|--:|---|
| A Analiza wymagań | kaskada | 10 | – |
| B Projekt architektury | kaskada | 8 | A (FS) |
| C Przygotowanie środowiska | kaskada | 5 | B (SS+3) |
| D Implementacja | **zwinnie** | ⌈120/30⌉·10 = 40 | B, C (FS) |
| E Dokumentacja użytkownika | kaskada | 15 | D (FF+2) |
| F Testy akceptacyjne | kaskada | 10 | D (FS) |
| G Wdrożenie | kaskada | 3 | E, F (FS) |
| M Odbiór | kamień milowy | 0 | G (FS) |

**Plan bazowy**

| | ES | EF | LS | LF | Zapas | Początek | Koniec |
|---|--:|--:|--:|--:|--:|---|---|
| A | 0 | 10 | 0 | 10 | 0 | 01.02 | 12.02 |
| B | 10 | 18 | 10 | 18 | 0 | 15.02 | 24.02 |
| C | 13 | 18 | 13 | 18 | 0 | 18.02 | 24.02 |
| D | 18 | 58 | 18 | 58 | 0 | 25.02 | 22.04 |
| E | 45 | 60 | 53 | 68 | 8 | 06.04 | 26.04 |
| F | 58 | 68 | 58 | 68 | 0 | 23.04 | 07.05 |
| G | 68 | 71 | 68 | 71 | 0 | 10.05 | 12.05 |
| M | 71 | 71 | 71 | 71 | 0 | 12.05 | 12.05 |

**Po dwóch sprintach** zespół wykonał 22 i 26 punktów. Zostały 72 punkty, a średnia prędkość wynosi 24.

| Wariant | Prędkość | Pozostałe sprinty | Czas D | Odbiór |
|---|--:|--:|--:|---|
| optymistyczny | 26 | 3 | 50 dni | 26.05.2027 |
| oczekiwany | 24 | 3 | 50 dni | 26.05.2027 |
| pesymistyczny | 22 | 4 | 60 dni | 10.06.2027 |

Odbiór przesuwa się z 12.05 na 26.05, czyli o 10 dni roboczych, choć nikt nie edytował harmonogramu. Gdyby backlog urósł o 10 punktów, wszystkie warianty dałyby 4 sprinty i odbiór 10.06.

![Plan bazowy i prognoza po dwóch sprintach](diagramy/10-przyklad-prognozy.png)

*Rysunek pokazuje wybrane zadania; C i E pominięto dla czytelności.*

**Postęp:** przy wagach faz 240 h (A–C), 960 h (D) i 240 h (E–G), ukończonej pierwszej fazie i nierozpoczętej ostatniej: `(240·100% + 960·40% + 240·0%) / 1440 = 43,3%`, bo 48 z 120 punktów to 40%.

Przykład jest testem automatycznym (`PlanningEngineTests`) i projektem pokazowym „Portal klienta” w aplikacji. Projekt pokazowy startuje tuż przed końcem drugiego sprintu. Prognoza opiera się wtedy tylko na pierwszym sprincie (22 punkty) i wskazuje 10.06; po zamknięciu drugiego zmienia się na 26.05.

Do zrobienia: odtworzyć tę samą sieć w MS Project i porównać wyniki.
