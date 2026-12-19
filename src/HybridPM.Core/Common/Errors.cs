namespace HybridPM.Core;

/// <summary>Naruszona reguła biznesowa; komunikat jest przeznaczony dla użytkownika.</summary>
public class DomainException(string message) : Exception(message);

/// <summary>Ktoś zmienił dane wcześniej.</summary>
public class ConflictException(string message = "Ktoś zmienił ten element przed chwilą. Odśwież stronę i spróbuj ponownie.") : Exception(message);

/// <summary>Brak obiektu albo brak dostępu do projektu; celowo nie rozróżniamy tych przypadków.</summary>
public class NotFoundException(string message = "Nie znaleziono elementu.") : Exception(message);

public class ForbiddenException(string message = "Twoja rola w projekcie nie pozwala na tę czynność.") : Exception(message);
