# 4. Model danych

Schemat powstanie z klas C# przez migracje Entity Framework Core (Code First).

## 4.1. Rdzeń: projekty, praca, planowanie

![ERD – rdzeń](diagramy/03-erd-rdzen.png)

## 4.2. Część wspierająca: ludzie, zasoby, współpraca

![ERD – część wspierająca](diagramy/04-erd-wsparcie.png)

![ERD – współpraca: komentarze, pliki, powiązania, powiadomienia](diagramy/12-erd-wspolpraca.png)

Ramki bez kolumn to tabele proste albo opisane na pierwszym diagramie. Nazwy są zapisane w stylu bazodanowym; w kodzie odpowiadają im klasy C#, np. `work_item` to `WorkItem`.

## 4.3. Najważniejsze decyzje

**Jedna tabela `work_item` dla obu metodyk.** Przechowuje zadania, kamienie milowe, epiki, historyjki, błędy i blok zwinny. To wzorzec Single Table Inheritance [13]. Zależności, komentarze i historia wskazują dzięki temu jedną tabelę. Ceną są kolumny puste dla części typów, których pilnują ograniczenia `CHECK`.

**Podejście projektu nie jest zapisane.** Wynika z trybów faz, więc nie może być z nimi sprzeczne.

**`project_id` powtórzone w `work_item`.** To świadome odstępstwo, potrzebne do unikalnego numeru zadania w projekcie. Zgodności z fazą pilnuje serwis, który jako jedyny tworzy zadania.

**Terminy są zapisane, choć wyliczane.** Przyspiesza to raporty. Zmienia je tylko moduł `planning`, w tej samej transakcji co dane wejściowe.

**Stan zadania to kolumna tablicy.** Nazwy kolumn są dowolne, a logika używa kategorii `TODO`, `DOING`, `DONE`.

**Zasobem w wersji 1.0 jest osoba.** Wymiar pracy jest w `app_user`, a przydziały wskazują użytkownika. Osobną tabelę zasobów z rodzajem (osoba, sprzęt, stanowisko) wprowadzi wersja 3.0, gdy będzie naprawdę potrzebna. Magazyn w wersji 2.0 dostanie własne tabele, które wskażą `project` i `work_item`; obecnych tabel nie trzeba będzie zmieniać.

**Pliki leżą poza bazą.** `attachment` przechowuje opis, a zawartość zapisana jest na dysku pod losową nazwą, w katalogu niedostępnym z przeglądarki. Baza pozostaje mała, ale kopia zapasowa musi objąć oba miejsca.

**Powiązania to nie zależności.** `work_item_link` mówi np., że historyjka realizuje wymaganie. W odróżnieniu od `dependency` nie wpływa na terminy.

## 4.4. Ograniczenia integralności

| Reguła | Gdzie pilnowana |
|---|---|
| Unikalne: e-mail, kod projektu, numer zadania w projekcie, numer sprintu w fazie | `UNIQUE` |
| Postęp 0–100, czas, punkty i godziny nieujemne, koniec nie przed początkiem | `CHECK` |
| Punkty tylko w historyjkach i błędach | `CHECK` |
| Kamień milowy ma czas 0 | `CHECK` |
| Zależność nie łączy zadania z samym sobą, para występuje raz | `CHECK`, `UNIQUE` |
| Najwyżej jeden aktywny sprint w fazie | częściowy indeks unikalny |
| Jeden blok zwinny w fazie zwinnej | częściowy indeks unikalny |
| Brak cykli, zgodność typu elementu z trybem fazy, sprint z tej samej fazy | serwis i testy |

Logowanie obsługuje ASP.NET Core Identity. `app_user` rozszerza jego tabelę użytkowników, a pozostałe tabele Identity pominięto na diagramie.

Klucze główne to UUID w wersji 7, także w `audit_event`. Usunięcie projektu oznacza archiwizację, nie kasowanie rekordów.

## 4.5. Indeksy początkowe

Poza indeksami kluczy głównych i unikalnych:

| Tabela | Kolumny | Zastosowanie |
|---|---|---|
| `work_item` | `(phase_id, position)` | harmonogram i backlog |
| `work_item` | `(column_id)`, `(sprint_id)` | tablica i sprint |
| `dependency` | `(predecessor_id)`, `(successor_id)` | sieć zadań |
| `assignment` | `(user_id)` | obciążenie |
| `item_transition` | `(work_item_id, at)` | czas cyklu |
| `audit_event` | `(project_id, at)`, `(entity_id, at)` | historia |

Kolejne indeksy powstaną tylko po analizie `EXPLAIN QUERY PLAN`.

## 4.6. Historia zmian

| Tabela | Odpowiada na pytanie |
|---|---|
| `audit_event` | kto, kiedy i co zmienił, opisane jednym zdaniem |
| `item_transition` | jak karta szła przez tablicę; podstawa do liczenia czasu cyklu |
| `baseline` i `baseline_item` | jaki był plan w dniu zatwierdzenia |

Aplikacja tylko dopisuje do `audit_event` i czyta z niej. Bazę tworzą i zmieniają wersjonowane migracje EF Core.

Wyjątkiem od zasady dopisywania jest anonimizacja konta, która zamienia nazwisko w historii na pseudonim. SQLite nie ma kont użytkowników, więc plik bazy chronią uprawnienia katalogu na serwerze. Administrator serwera może zmienić historię i trzeba to uczciwie napisać w pracy.
