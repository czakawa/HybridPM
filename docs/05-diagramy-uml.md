# 5. Diagramy UML

Wersje wstępne do akceptacji.

## 5.1. Przypadki użycia
![Przypadki użycia](diagramy/01-przypadki-uzycia.png)

## 5.2. Klasy dziedziny
![Klasy](diagramy/05-klasy.png)

`Phase` jest klasą abstrakcyjną. Reszta systemu pyta fazę o postęp, nie sprawdzając jej metodyki (wzorzec Strategia w prostej postaci).

## 5.3. Sekwencja: zamknięcie sprintu
Najważniejszy scenariusz pracy: dane zwinne zmieniają terminy kaskadowe.

![Zamknięcie sprintu](diagramy/06-sekwencja-zamkniecie-sprintu.png)

## 5.4. Sekwencja: karta na tablicy i Gantt
![Karta i Gantt](diagramy/07-sekwencja-karta-gantt.png)

## 5.5. Aktywność: projekt hybrydowy
![Aktywność](diagramy/08-aktywnosc-projekt-hybrydowy.png)

## 5.6. Stany fazy
![Stany fazy](diagramy/09-stany-fazy.png)

## 5.7. Opis wybranego przypadku użycia

**UC13 Zaplanuj i zamknij sprint (część: zamknięcie)**

| Pole | Treść |
|---|---|
| Aktor | właściciel produktu lub kierownik projektu |
| Warunek początkowy | w fazie trwa aktywny sprint |
| Przebieg główny | 1. Aktor wybiera „Zamknij sprint”. 2. System pokazuje elementy wykonane i niewykonane. 3. Aktor potwierdza. 4. System zapisuje wykonane punkty i zwraca resztę do backlogu. 5. System przelicza prędkość, prognozę i harmonogram. 6. System pokazuje stary i nowy termin projektu. |
| Przebieg alternatywny | 5a. Prędkość wynosi 0: sprint zostaje zamknięty, a system informuje, że nie może podać prognozy. |
| Wyjątek | 4a. Ktoś zamknął sprint wcześniej: system odświeża dane i niczego nie zapisuje. |
| Wynik | sprint zamknięty, tablica i Gantt są zgodne |
| Wymagania | WF-22, WF-29, WF-30, WF-31 |
