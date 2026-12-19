# 1. Analiza i wymagania

## 1.1. Problem

Projekt informatyczny rzadko mieści się w jednej metodyce. Umowa, budżet i odbiór wymagają dat oraz etapów, a samo wytwarzanie oprogramowania łatwiej prowadzić w sprintach. W badaniu Klünder i in. (2019) podejścia hybrydowe stosowało 76,8% firm [2], a Kuhrmann i in. (2017) opisują je jako efekt naturalnej ewolucji procesu, opartej na doświadczeniu i pragmatyzmie [1].

Kłopot pojawia się na styku. Harmonogram operuje dniami i zależnościami, sprinty punktami i prędkością zespołu. Gdy zespół zwalnia, kierownik musi sam przeliczyć skutek dla testów, wdrożenia i odbioru.

**Pytanie projektowe pracy:** jak połączyć harmonogram sieciowy z danymi ze sprintów, aby zmiana tempa zespołu zwinnego automatycznie zmieniała terminy prac kaskadowych?

## 1.2. Cel i cele szczegółowe

Celem głównym jest zaprojektowanie i wykonanie aplikacji webowej, w której jeden projekt łączy fazy kaskadowe i zwinne, a postęp i terminy są liczone wspólnie.

1. Zdefiniować model projektu hybrydowego, w którym metodykę wybiera się dla fazy.
2. Wykonać silnik harmonogramu z czterema typami zależności i ścieżką krytyczną.
3. Powiązać prędkość zespołu z harmonogramem i wyznaczać prognozę terminu.
4. Zapewnić zgodność danych na tablicy Kanban i na wykresie Gantta.
5. Zweryfikować rozwiązanie testami oraz porównaniem z wynikami wzorcowymi.

## 1.3. Co zmienia tytuł pracy względem pierwotnego planu

| Element planu | Decyzja | Powód |
|---|---|---|
| Kanban, Gantt, zasoby, raporty | zostają | oba skrzydła metodyki są potrzebne |
| Faza z trybem, backlog, sprinty, prędkość, bramki, wspólny postęp | **dochodzą** | bez nich aplikacja nie jest hybrydowa; w planie ich nie było |
| Rola właściciela produktu | **dochodzi** | ktoś musi odpowiadać za kolejność backlogu |
| Magazyn | wersja 2.0 | poza tematem pracy, opis w rozdz. 8 |
| Infrastruktura: budynki, maszyny, stanowiska, przeglądy | wersja 3.0 | poza tematem pracy, opis w rozdz. 8 |
| Przygotowanie modelu danych pod przyszłość | odłożone do wersji 2.0 i 3.0 | puste tabele „na zapas” trudno uzasadnić w pracy |
| Samodzielna rejestracja | konto zakłada administrator | system jest wewnętrzny, otwarta rejestracja zwiększa ryzyko |

## 1.4. Istniejące rozwiązania (przegląd wstępny)

| Narzędzie | Część zwinna | Część kaskadowa | Uwagi |
|---|---|---|---|
| Trello | tablice i karty | podstawowe osie czasu przez dodatki [P1] | proste, bez pełnego harmonogramu |
| Microsoft Project (desktop) | tablice zadań i sprinty [P2] | pełny harmonogram | te same zadania widać na tablicy i na Gantcie; usługa Project Online została wycofana 30.09.2026, wersja desktop działa dalej [P3] |
| Jira | Scrum i Kanban | oś czasu, w planie Premium także plany wielu zespołów [P4] | według zewnętrznej recenzji bez wbudowanej ścieżki krytycznej i planu bazowego [P5]; do sprawdzenia |
| OpenProject | backlog, sprinty, tablice | Gantt, porównanie z planem bazowym | producent wprost opisuje pracę hybrydową [P6] |

**Wniosek, którego trzeba pilnować w pracy:** nie można napisać, że narzędzi hybrydowych nie ma. MS Project i OpenProject łączą oba podejścia. Proponowany wyróżnik jest węższy: metodyka jest cechą *fazy*, a *zmierzona prędkość zespołu* sama zmienia czas trwania fazy w sieci zależności.

**Do zrobienia w rozdziale 2:** odtworzyć przykład z [dokumentu 2](02-model-hybrydowy.md) w MS Project i OpenProject oraz sprawdzić, czy zamknięcie słabszego sprintu przesuwa tam testy i wdrożenie. Dopiero ten test potwierdzi albo obali wyróżnik.

### Co bierzemy z MS Project, a co z Trello

MS Project jest wzorem części planistycznej, a Trello codziennej pracy z zadaniami. Przejmujemy sposób działania, nie wygląd, ikony ani nazwy handlowe.

| Wzór | Rozwiązanie | Jak działa u nas | Wymagania |
|---|---|---|---|
| **MS Project** | widok „tabela i Gantt” obok siebie | główny ekran harmonogramu | WF-27, WF-42 |
| | hierarchia zadań i numery WBS | fazy są najwyższym poziomem | WF-24 |
| | poprzednicy FS, SS, FF, SF z opóźnieniem | tabela, skrót `3FS+2` i rysowanie strzałek | WF-25, WF-43 |
| | automatyczne terminy i ścieżka krytyczna | własny silnik CPM | WF-26 |
| | plan bazowy | cienki pasek pod paskiem bieżącym | WF-28 |
| | obciążenie zasobów | tabela osób i tygodni | WF-36 |
| **Trello** | listy i karty, przeciąganie | tablica sprintu i fazy | WF-12, WF-13 |
| | szybkie dodanie karty | samo wpisanie tytułu | WF-41 |
| | okno karty | opis, checklista, komentarze, etykiety, osoby | WF-15 |
| **Nasze połączenie** | to samo zadanie w obu widokach | zmiana w jednym od razu w drugim | WF-33 |
| | sprinty sterują harmonogramem | blok zwinny i prognoza | WF-29, WF-30, WF-31 |

## 1.5. Aktorzy i uprawnienia

Role systemowe to administrator i użytkownik. Pozostałe role są przydzielane osobno w każdym projekcie.

| Czynność | Kierownik projektu | Właściciel produktu | Członek zespołu | Obserwator |
|---|:-:|:-:|:-:|:-:|
| Podgląd projektu i raportów | ✓ | ✓ | ✓ | ✓ |
| Komentarze i załączniki | ✓ | ✓ | ✓ | – |
| Zmiana stanu zadania | ✓ | ✓ | ✓ | – |
| Kolejność backlogu, planowanie i zamykanie sprintu | ✓ | ✓ | – | – |
| Fazy, harmonogram, plan bazowy, zespół | ✓ | – | – | – |
| Decyzja na bramce | ✓ | – | – | – |

Administrator zarządza kontami i kalendarzami. Nie widzi treści projektów, do których nie należy.

## 1.6. Wymagania funkcjonalne

Priorytet: **M** – konieczne do końca stycznia, **S** – ważne, robione po wszystkich M, **C** – prawdopodobnie po obronie. Każde wymaganie M dostanie co najmniej jeden test automatyczny.

### Konta i dostęp
| ID | Wymaganie | Prio |
|---|---|:-:|
| WF-01 | Administrator zakłada konto, a użytkownik ustawia hasło z jednorazowego linku. | M |
| WF-02 | Użytkownik loguje się i wylogowuje; blokada konta unieważnia jego trwające sesje. | M |
| WF-03 | Administrator blokuje i anonimizuje konto; historia projektu pozostaje spójna. | S |
| WF-04 | Kierownik dodaje osoby do projektu i nadaje im role. | M |
| WF-05 | Serwer odrzuca każdą operację wykraczającą poza rolę w danym projekcie. | M |

### Projekty, fazy i bramki
| ID | Wymaganie | Prio |
|---|---|:-:|
| WF-06 | Kierownik tworzy, edytuje i archiwizuje projekt (kod, opis, daty, priorytet, status, opcjonalny budżet). | M |
| WF-07 | Projekt powstaje z szablonu: kaskadowy, Scrum albo hybrydowy (analiza i projekt → sprinty → testy i wdrożenie). | M |
| WF-08 | **Każda faza ma tryb kaskadowy albo zwinny.** Tryb można zmienić tylko przed rozpoczęciem fazy. | M |
| WF-09 | Fazę może zamykać bramka z kryteriami i decyzją: przyjęta, warunkowa, odrzucona. | M |
| WF-10 | Bramka blokująca nie pozwala zacząć fazy zależnej bez pozytywnej decyzji. | M |
| WF-11 | Projekt i zadanie mają załączniki. | C |

### Zadania i tablica
| ID | Wymaganie | Prio |
|---|---|:-:|
| WF-12 | Kierownik definiuje kolumny tablicy; każda należy do kategorii: do zrobienia, w toku, gotowe. | M |
| WF-13 | Użytkownik przenosi karty metodą „przeciągnij i upuść” albo wybiera kolumnę z listy. | M |
| WF-14 | Kolumna może mieć limit pracy w toku (WIP). | S |
| WF-15 | Zadanie ma opis, osoby, priorytet, termin, etykiety, checklistę i komentarze. | M |
| WF-16 | Użytkownik filtruje i wyszukuje zadania. | M |
| WF-17 | System zapisuje, kto, kiedy i co zmienił w zadaniu. | M |
| WF-18 | Zadanie wskazuje wymaganie, które realizuje, także między fazami. | C |
| WF-41 | Kartę dodaje się szybko na dole kolumny, podając sam tytuł (wzór: Trello). | M |

### Część zwinna
| ID | Wymaganie | Prio |
|---|---|:-:|
| WF-19 | Faza zwinna ma backlog złożony z epików, historyjek i błędów z punktami. | M |
| WF-20 | Właściciel produktu ustala kolejność backlogu. | M |
| WF-21 | Sprint ma cel, daty i zakres; w fazie trwa naraz najwyżej jeden sprint. | M |
| WF-22 | Zamknięcie sprintu zapisuje wykonane punkty i zwraca resztę do backlogu. | M |
| WF-23 | System pokazuje wykres spalania sprintu i historię prędkości. | M |

### Część kaskadowa
| ID | Wymaganie | Prio |
|---|---|:-:|
| WF-24 | Zadania tworzą hierarchię; zadanie zbiorcze wylicza daty z podzadań. | M |
| WF-25 | Zależności FS, SS, FF i SF z opóźnieniem lub wyprzedzeniem; system odrzuca cykle. | M |
| WF-26 | System wylicza terminy, zapasy i ścieżkę krytyczną z uwzględnieniem dni wolnych. | M |
| WF-27 | Wykres Gantta pokazuje zadania, zależności, kamienie milowe i ścieżkę krytyczną oraz pozwala zmieniać daty. | M |
| WF-28 | Kierownik zapisuje plan bazowy i porównuje z nim stan bieżący. | M |
| WF-42 | Obok Gantta jest tabela zadań z numerem WBS, czasem, datami i poprzednikami, edytowana w miejscu (wzór: MS Project). | M |
| WF-43 | Poprzedników wpisuje się skrótem, np. `3FS+2` albo `5SS-1`. | S |

### Połączenie metodyk
| ID | Wymaganie | Prio |
|---|---|:-:|
| WF-29 | **Faza zwinna jest na Gantcie blokiem, którego czas wynika z backlogu i prędkości.** | M |
| WF-30 | **Zamknięcie sprintu i zmiana zakresu automatycznie przeliczają terminy dalszych faz.** | M |
| WF-31 | System podaje termin projektu w trzech wariantach: optymistycznym, oczekiwanym i pesymistycznym. | M |
| WF-32 | System liczy jeden procent postępu dla faz obu typów i pokazuje jego składowe. | M |
| WF-33 | Zmiana stanu na tablicy aktualizuje Gantta i odwrotnie. | M |

### Zasoby, raporty, powiadomienia
| ID | Wymaganie | Prio |
|---|---|:-:|
| WF-34 | Osoba ma wymiar pracy, kalendarz i nieobecności. | S |
| WF-35 | Osoby przydziela się w godzinach do zadań kaskadowych i w procentach do faz zwinnych. | M |
| WF-36 | System pokazuje tygodniowe obciążenie i oznacza przeciążenie, łącznie ze wszystkich projektów. | M |
| WF-37 | Dashboard pokazuje projekty aktywne i zagrożone, zadania według stanu, zadania po terminie i najbliższe terminy. | M |
| WF-38 | Raporty filtruje się według projektu, osoby i okresu. | S |
| WF-39 | Powiadomienia w aplikacji o przydziale, zbliżającym się terminie i przesunięciu projektu. | C |
| WF-40 | Eksport raportu do CSV. | C |

## 1.7. Wersje systemu

| Wersja | Zakres |
|---|---|
| **1.0 – praca inżynierska** | użytkownicy, projekty hybrydowe, Kanban, sprinty, Gantt, zasoby ludzkie, dashboard |
| 2.0 | magazyn: kartoteki, stany, przyjęcia i wydania, rezerwacje materiałów na projekty |
| 3.0 | infrastruktura: budynki, maszyny, stanowiska, rezerwacje sprzętu, przeglądy i awarie |

Poza zakresem wersji 1.0 są też: praca wielu zespołów nad jednym backlogiem, automatyczne bilansowanie zasobów, import z MS Project, powiadomienia e-mail, aplikacja mobilna.

## 1.8. Wymagania niefunkcjonalne

Wartości są celami projektowymi, nie wynikami. Wyniki pojawią się po pomiarze w etapie 11.

| ID | Wymaganie | Sposób sprawdzenia |
|---|---|---|
| WN-01 | Przeliczenie sieci 1000 zadań i 1500 zależności w czasie do 200 ms. | test wydajności silnika |
| WN-02 | 95% odpowiedzi serwera do 500 ms przy 50 równoczesnych użytkownikach. | test obciążeniowy, środowisko opisane w pracy |
| WN-03 | Gantt z 500 wierszami otwiera się do 2 s. | pomiar w przeglądarce |
| WN-04 | Hasła przechowywane jako skróty przez ASP.NET Core Identity; ciasteczko logowania HttpOnly i Secure. | przegląd kodu, test |
| WN-05 | Spełnione wybrane wymagania OWASP ASVS 5.0 poziomu 1. | lista kontrolna w załączniku |
| WN-06 | Dane sprawdzane po stronie klienta i serwera według tych samych atrybutów modelu. | testy kontrolerów |
| WN-07 | Dwie równoczesne edycje nie nadpisują się po cichu. | test konfliktu wersji |
| WN-08 | Historia zmian tylko do dopisywania. | uprawnienia bazy, test |
| WN-09 | Codzienna kopia zapasowa i sprawdzone odtworzenie. | protokół z próby |
| WN-10 | RODO: minimum danych, eksport danych osoby, anonimizacja konta. | test scenariusza |
| WN-11 | Interfejs po polsku, motyw jasny i ciemny, szerokość od 360 px (Gantt od 1024 px). | testy interfejsu |
| WN-12 | Kontrast i obsługa formularzy z klawiatury zgodne z WCAG 2.2 AA. | narzędzie automatyczne i test ręczny |
| WN-13 | Uruchomienie z Visual Studio według krótkiej instrukcji: klonowanie, baza, F5. | próba na czystym komputerze |
| WN-14 | Pokrycie testami silnika planowania co najmniej 90% gałęzi. | raport pokrycia |

## 1.9. Jak sprawdzimy, że cel został osiągnięty

1. **Poprawność:** wyniki silnika zgadzają się z przykładem policzonym niezależnie ([dokument 2](02-model-hybrydowy.md)) oraz z tą samą siecią w MS Project.
2. **Kompletność:** tabela śladowania wymaganie → moduł → test → wynik.
3. **Użyteczność:** krótkie scenariusze dla kilku osób i ankieta SUS. Liczbę osób i zgodę promotora trzeba ustalić.
4. **Przydatność:** ten projekt dyplomowy jest prowadzony hybrydowo, więc jego własny plan posłuży jako dane testowe.

## Źródła przeglądu

Pozycje [1] i [2] są w [bibliografii](07-bibliografia.md). Dostęp do stron: 19.12.2026.

- [P1] Atlassian, https://www.atlassian.com/agile/project-management/project-timeline-software
- [P2] Microsoft, https://support.microsoft.com/en-US/project/use-task-boards-in-microsoft-project-online-desktop-client
- [P3] Microsoft, https://learn.microsoft.com/planner/prepare-for-project-online-retirement
- [P4] Atlassian, https://www.atlassian.com/software/jira/features/gantt-chart-software
- [P5] ClickUp (konkurent Jiry, więc źródło stronnicze), https://clickup.com/learn/topic/project-management/tools/jira/gantt-charts/
- [P6] OpenProject, https://www.openproject.org/blog/hybrid-project-management-example/
