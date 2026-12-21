# 6. Harmonogram i ryzyka

## 6.1. Założenia

- Praca gotowa do **31.01.2027**. Przyjęto koniec stycznia; dokładną datę trzeba potwierdzić.
- Obrona najwcześniej w marcu 2027, więc luty jest zapasem na poprawki.
- Poprzedni plan zakładał 22 tygodnie po 15 godzin, czyli 330 godzin. W sześć tygodni byłoby to około 55 godzin tygodniowo, dlatego zakres został zmniejszony, a tekst pracy powstaje równolegle z kodem.

## 6.2. Plan

**Uwaga:** kolumna „Tekst pracy” odnosi się do dawnych rozdziałów. Obowiązuje układ sekcji i plan z [dokumentu 11](11-wymagania-uczelni.md).

**Stan na 19.12.2026:** kod z zakresu S1–S5 powstał wcześniej niż w planie. Zostaje próba wdrożenia na serwerze firmy, sprawdzenie i poprawki, więc czas z planu można przeznaczyć na testy z użytkownikami i tekst pracy. Szczegóły: [stan realizacji](08-stan-realizacji.md).

![Harmonogram](diagramy/11-harmonogram-pracy.png)

| Termin | Aplikacja | Tekst pracy | Kiedy gotowe |
|---|---|---|---|
| 19–23.12 | E1–E3: wymagania, architektura, model danych | rozdz. 1, plan rozdz. 2 | **Bramka 1:** promotor zna zakres |
| 24–27.12 | przerwa świąteczna | – | – |
| 28.12–03.01 | **S1:** rozwiązanie w VS, baza, logowanie, projekty, fazy, bramki | rozdz. 2 | projekt hybrydowy da się utworzyć i przejść przez bramkę |
| 04–10.01 | **S2:** tablica, karty, backlog, sprinty | rozdz. 3 i 4 | sprint da się zaplanować i zamknąć |
| 11–17.01 | **S3:** silnik CPM, tabela zadań, Gantt, plan bazowy | rozdz. 5 | plan bazowy z dokumentu 2 przechodzi jako test |
| 18–22.01 | **S4:** blok zwinny, prognoza, wspólny postęp | rozdz. 6 | zamknięcie sprintu przesuwa odbiór na 26.05 |
| 23–25.01 | **S5:** przydziały, obciążenie, dashboard | rozdz. 6 | **Bramka 2:** działają wszystkie wymagania M, koniec dodawania funkcji |
| 26–28.01 | testy całości i poprawki | rozdz. 7, prawdziwe wyniki | brak błędów blokujących |
| 29–31.01 | instrukcja i dane pokazowe | rozdz. 8, bibliografia, korekta | **Bramka 3:** praca gotowa do złożenia |
| luty | poprawki promotora, wymagania S | poprawki, prezentacja | próba obrony |

Silnik CPM jest niezależny od reszty. Jeśli S1 lub S2 skończy się wcześniej, zaczynamy go od razu.

## 6.3. Co wyciąć, gdy zabraknie czasu

1. Wszystkie wymagania C i S.
2. Obciążenie zasobów: zostaje sam przydział osób.
3. Dashboard: zostają projekty zagrożone i zadania po terminie.
4. Zależności SS, FF i SF w interfejsie: silnik je liczy, a na ekranie zostaje FS.

**Nie wycinać S4.** Bez niego praca nie odpowiada tytułowi.

## 6.4. Ryzyka

| Ryzyko | Prawdopod. | Wpływ | Reakcja |
|---|:-:|:-:|---|
| Sześć tygodni nie wystarczy | wysokie | wysoki | lista cięć, kontrola w każdą niedzielę, luty jako zapas, jeśli uczelnia pozwoli |
| Tekst pracy odłożony na koniec | wysokie | wysoki | rozdział w każdym tygodniu |
| Promotor zmieni zakres w styczniu | średnie | wysoki | wysłać dokumenty 1 i 2 przed świętami |
| Zasady uczelni dotyczące użycia AI | nieznane | wysoki | zapytać w tej samej wiadomości, prowadzić rejestr użycia |
| Darmowy Gantt nie narysuje planu bazowego lub bloku zwinnego | średnie | średni | próba pierwszego dnia S3, zapasowo dodatkowe wiersze wykresu |
| Błędy w obliczeniach terminów | średnie | wysoki | przykład wzorcowy i porównanie z MS Project |
| Słaba znajomość własnego kodu na obronie | średnie | wysoki | po każdym sprincie omówić kod i samodzielnie wykonać drobną zmianę |
