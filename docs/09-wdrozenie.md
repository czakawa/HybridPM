# 9. Wdrożenie: serwer i jeden komputer

## 9.1. Środowisko klienta

Firma ma serwery Windows i udostępnianie plików przez serwer. Nie ma dostępu do Azure ani do części stron zewnętrznych. Aplikacja musi więc działać w całości w sieci firmowej.

## 9.2. Rozwiązanie

![Wdrożenie](diagramy/13-wdrozenie.png)

| Wariant | Ocena |
|---|---|
| **Usługa Windows na jednym serwerze** | **wybrany**: jedna instalacja, wspólne dane, pracownicy używają przeglądarki |
| IIS na tym samym serwerze | możliwy, ale wymaga roli IIS i dodatkowego pakietu .NET |
| Program na każdym komputerze, baza na udziale sieciowym | odrzucony: blokady plików w sieci bywają zawodne i SQLite może uszkodzić bazę |
| Azure | niedostępny |

Biblioteki JavaScript, czcionki i .NET są w paczce. Uruchomiona aplikacja nie pobiera niczego z internetu. Udział plików służy tylko do przekazania paczki i przechowania kopii zapasowych. Aplikacja odmawia startu, gdy katalog danych leży na dysku sieciowym.

### Wersja na jeden komputer

| | Serwer | Jeden komputer |
|---|---|---|
| Użytkownicy | zespół, wspólne dane | jedna osoba |
| Uruchamianie | usługa Windows, działa stale | ikona na pulpicie |
| Widoczność | sieć firmowa | tylko ten komputer (`localhost`) |
| Dane | `C:\ProgramData\HybridPM` | `%LOCALAPPDATA%\HybridPM` |
| Prawa administratora | potrzebne przy instalacji | niepotrzebne |
| Logowanie | do 10 godzin | pamiętane 30 dni |

To ten sam program z parametrem `--lokalnie`, więc reguły, obliczenia i testy są wspólne. Aplikacja otwiera się w oknie Edge bez paska adresu. Jeśli na komputerze nie ma Edge, otwiera się domyślna przeglądarka. Bazę i załączniki można przenieść między wersjami o tym samym numerze.

Ograniczenie: kilka osób z wersją lokalną ma osobne dane i aplikacja ich nie łączy. Do wspólnej pracy potrzebny jest serwer.

## 9.3. Ustalenia z działem IT

1. Pisemna zgoda na testy i na użycie wyników w pracy dyplomowej. Czy nazwę firmy trzeba ukryć?
2. Wersja systemu Windows Server i wolny port (8080, dla HTTPS 8443).
3. Czy AppLocker lub WDAC blokuje niepodpisane programy i skrypty?
4. Jak wolno wnieść plik: pendrive, udział, poczta? Kto skanuje go antywirusem?
5. Czy firma ma własny urząd certyfikatów dla HTTPS?
6. Czy folder kopii może trafić do firmowego backupu?

## 9.4. Plan testów w firmie

| Etap | Gdzie | Co sprawdzić | Wynik |
|---|---|---|---|
| **T1** | własny komputer z wyłączoną siecią | wersja lokalna, `zainstaluj.cmd`: konto, projekt pokazowy, zamknięcie sprintu | do wykonania |
| **T2** | jeden komputer firmowy | to samo; czy zabezpieczenia firmy nie blokują programu | do wykonania |
| **T3** | serwer testowy lub maszyna wirtualna | `instaluj.ps1`, wejście z drugiego komputera, restart serwera | do wykonania |
| **T4** | serwer testowy | odtworzenie kopii, aktualizacja do kolejnej wersji | do wykonania |
| **T5** | serwer, HTTPS | 3–5 osób wykonuje zadania z listy, ankieta | do wykonania |

Na etapach T1–T4 używać tylko danych zmyślonych. Prawdziwe dane i hasła dopiero po włączeniu HTTPS.

**Zadania dla osób testujących (T5):** utwórz projekt hybrydowy; dodaj trzy zadania i zależność; zaplanuj i zamknij sprint; powiedz, o ile przesunął się odbiór i dlaczego; znajdź osobę przeciążoną. Zapisywać czas, błędy i uwagi.

## 9.5. Dostarczenie

1. `wdrozenie\zbuduj-paczke.ps1` tworzy dwa pliki ZIP, serwerowy i lokalny, każdy z programem, .NET, skryptami i instrukcją. Punkty 2–4 dotyczą wersji serwerowej.
2. Administrator dostaje ZIP i osobno sumę SHA256, którą porównuje.
3. `instaluj.ps1` zakłada usługę na koncie bez praw administratora i ogranicza dostęp do danych.
4. Nowa wersja to nowa paczka i ten sam skrypt. Dane zostają, a przy nieudanym starcie wraca poprzednia wersja.

## 9.6. Ograniczenia

- Pliki nie są podpisane cyfrowo.
- Poprawki bezpieczeństwa .NET przychodzą z nową paczką, więc ktoś musi ją wydać.
- Aplikacja nie wysyła poczty; link do hasła przekazuje administrator.
- Logowanie kontem domenowym Windows nie jest obsługiwane. To kandydat do następnej wersji.
