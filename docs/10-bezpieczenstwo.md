# 10. Przegląd bezpieczeństwa

Data: 19.12.2026. Zakres: cały kod aplikacji i próby ataku na działającą aplikację.

**To przegląd wewnętrzny, a nie niezależny audyt ani test penetracyjny.** Próby wykonano w środowisku roboczym bez prawdziwej bazy SQLite. Testy automatyczne z klasy `SecurityTests` przeszły 19.12.2026 także w Visual Studio na prawdziwej bazie. Prób logowania, CSRF i XSS w przeglądarce one nie obejmują. Pełnej zgodności z OWASP ASVS nie badano.

## 10.1. Co działało już wcześniej

| Próba | Wynik |
|---|---|
| Osoba spoza projektu otwiera 7 jego stron i wysyła 8 rodzajów zmian | 404, nic się nie zmienia |
| Obserwator wysyła te same zmiany | 403 |
| Członek zespołu zmienia harmonogram albo nadaje sobie rolę kierownika | 403 |
| Zwykła osoba wchodzi do kont | brak dostępu |
| Żądanie bez tokenu CSRF | 400 |
| Link logowania z obcym adresem powrotu | powrót na pulpit aplikacji |
| Kod JavaScript w nazwach zadań, komentarzach, kolumnach i etykietach, z wyłączoną ochroną CSP | na żadnej z 12 stron się nie wykonał |
| SQL w polach | EF Core używa parametrów; jedyne własne zapytania nie zawierają danych użytkownika |

## 10.2. Znalezione i poprawione luki

Waga to ocena autora przeglądu.

| Nr | Luka | Waga | Poprawka |
|---|---|:-:|---|
| L1 | Osoba usunięta z zespołu nadal dostawała powiadomienia z treścią projektu | wysoka | usunięcie z zespołu kasuje powiadomienia i niewykonane przydziały; powiadomienia idą tylko do obecnych członków |
| L2 | Z czasu odpowiedzi i komunikatu logowania dało się odczytać, które konta istnieją (89 ms wobec 12 ms) | średnia | jeden komunikat, wyrównany czas |
| L3 | Brak limitu prób logowania na wielu kontach z jednego komputera | średnia | 20 prób na minutę z adresu; nadal blokada konta po 5 błędach |
| L4 | Administratorem zostawała pierwsza osoba z sieci | wysoka | pierwsze konto można założyć tylko na samym serwerze |
| L5 | Generowanie linku do hasła i logowania nie zostawiały śladu | średnia | dziennik bezpieczeństwa dla administratora |
| L6 | Limity długości tekstów sprawdzała tylko przeglądarka, bo SQLite ich nie pilnuje | średnia | sprawdzenie przed każdym zapisem |
| L7 | Rok 9999, 2 mld punktów lub nieistniejący typ zależności powodowały błąd 500 albo trafiały do bazy | średnia | granice dat, godzin, punktów, etykiet i długości prognozy |
| L8 | Program z rozszerzeniem `.pdf` był przyjmowany jako dokument | średnia | sprawdzanie początku pliku; limit 1 GB na projekt |
| L9 | Przyjmowane były hasła typu „Haslo12345” | średnia | lista łatwych haseł, zakaz imienia, nazwiska i e-maila |
| L10 | 100 000 powtórzeń przy skrócie hasła, mniej niż zaleca OWASP | niska | 220 000 |
| L11 | Dane JSON mogły zostać w pamięci przeglądarki | niska | `Cache-Control: no-store` |
| L12 | Biblioteka SQLite starsza niż 3.50.2 ma lukę CVE-2025-6965 | nie dotyczy | test z 19.12.2026 potwierdził wersję bez tej luki; skrypt paczki przerywa pracę, gdy NuGet zgłasza lukę |

Biblioteki JavaScript sprawdzono poleceniem `npm audit` 19.12.2026: brak zgłoszonych luk.

## 10.3. Co zostaje do decyzji lub zrobienia

| Ryzyko | Co zrobić |
|---|---|
| **Bez HTTPS hasła idą siecią otwartym tekstem** | włączyć HTTPS przed wpisaniem prawdziwych danych; strona logowania ostrzega o braku szyfrowania |
| Baza i kopie nie są szyfrowane | BitLocker na serwerze i laptopach, ograniczony dostęp do folderu kopii |
| Brak logowania dwuskładnikowego i kont domenowych | kandydat do wersji 2.0 |
| Załączniki nie są skanowane | antywirus na serwerze powinien obejmować `uploads`; stare pliki Office mogą zawierać makra |
| Wylogowanie nie unieważnia skradzionego wcześniej ciasteczka | zmiana hasła kończy wszystkie sesje w ciągu minuty |
| Każdy zalogowany może założyć projekt i widzi wtedy listę osób | ustalić z firmą, czy to dopuszczalne |
| Administrator serwera może zmienić bazę i historię | ograniczyć krąg administratorów |
| Usunięte dane osobowe zostają w kopiach zapasowych | przy domyślnych ustawieniach znikają po 14 kopiach; kopie firmowe według zasad firmy |
| Dziennik logowań to dane osobowe i nie ma terminu usuwania | ustalić z firmą okres przechowywania |
| Brak podpisu cyfrowego programu | certyfikat do podpisywania kodu, jeśli aplikacja trafi do innych firm |

## 10.4. Wymagania prawne i dostępność

Lista kontrolna z 19.12.2026. To ocena autora, a nie porada prawna.

| Wymaganie | Potrzebne | Stan |
|---|---|---|
| Informacja o prywatności | tak | dodana strona „Prywatność i licencje”; firma uzupełnia swoje dane w `ustawienia.json` |
| Informacja o plikach cookie | tak | na tej samej stronie |
| Baner zgody na cookie | nie | tylko pliki niezbędne, brak reklam i statystyk |
| Minimum danych | tak | było: nieobecność bez przyczyny, brak zbędnych pól |
| Przegląd bibliotek i licencji | tak | lista na stronie, pliki licencji w aplikacji |
| Usunięcie i kopia danych | tak | było: „Usuń dane”, „Pobierz moje dane” |
| Opisy dla czytników, kontrast, klawiatura | tak | axe-core, reguły WCAG A i AA, 10 stron i karta w dwóch motywach: kontrast poprawiony, potem 0 naruszeń; narzędzie automatyczne nie zastępuje testu ręcznego |
| Regulamin | dopiero przy sprzedaży lub udostępnieniu obcym firmom | brak |
| Zwroty, opłaty, opinie, wypis z newslettera, zgoda rodzica | nie | aplikacja nie sprzedaje, nie wysyła reklam i jest narzędziem pracy |

## 10.5. Źródła

- OWASP Password Storage Cheat Sheet: https://cheatsheetseries.owasp.org/cheatsheets/Password_Storage_Cheat_Sheet.html
- CVE-2025-6965 w zależnościach Microsoft.Data.Sqlite: https://github.com/dotnet/efcore/issues/38476
