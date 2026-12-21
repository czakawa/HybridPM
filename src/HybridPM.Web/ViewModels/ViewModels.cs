using System.ComponentModel.DataAnnotations;
using HybridPM.Core;

namespace HybridPM.Web.ViewModels;

/// <summary>Dane menu projektu, wspólne dla jego stron.</summary>
public sealed record ProjectNav(Guid Id, string Code, string Name, ProjectRole Role, ProjectStatus Status)
{
    public bool IsOpen => Status is not (ProjectStatus.Archived or ProjectStatus.Completed);
    public bool CanManage => Role == ProjectRole.Manager && IsOpen;
    public bool CanOwnBacklog => Role is ProjectRole.Manager or ProjectRole.ProductOwner && IsOpen;
    public bool CanContribute => Role != ProjectRole.Viewer && IsOpen;
}

// ---------- Konta ----------

public class LoginModel
{
    [Required(ErrorMessage = "Podaj adres e-mail."), EmailAddress(ErrorMessage = "Adres e-mail jest nieprawidłowy."), StringLength(256, ErrorMessage = "Najwyżej {1} znaków."), Display(Name = "E-mail")]
    public string Email { get; set; } = "";
    [Required(ErrorMessage = "Podaj hasło."), StringLength(128, ErrorMessage = "Najwyżej {1} znaków."), DataType(DataType.Password), Display(Name = "Hasło")]
    public string Password { get; set; } = "";
    public string? ReturnUrl { get; set; }
}

public class PasswordModel
{
    [Required(ErrorMessage = "Podaj nowe hasło."), StringLength(128, ErrorMessage = "Najwyżej {1} znaków."), DataType(DataType.Password), Display(Name = "Nowe hasło")]
    public string Password { get; set; } = "";
    [Compare(nameof(Password), ErrorMessage = "Hasła są różne."), StringLength(128, ErrorMessage = "Najwyżej {1} znaków."), DataType(DataType.Password), Display(Name = "Powtórz hasło")]
    public string Repeat { get; set; } = "";
}

public class SetPasswordModel : PasswordModel
{
    public Guid UserId { get; set; }
    public string Token { get; set; } = "";
}

public class ChangePasswordModel : PasswordModel
{
    [Required(ErrorMessage = "Podaj obecne hasło."), StringLength(128, ErrorMessage = "Najwyżej {1} znaków."), DataType(DataType.Password), Display(Name = "Obecne hasło")]
    public string Current { get; set; } = "";
}

public class SetupModel : PasswordModel
{
    [Required(ErrorMessage = "Podaj imię i nazwisko."), StringLength(120, ErrorMessage = "Najwyżej {1} znaków."), Display(Name = "Imię i nazwisko")]
    public string DisplayName { get; set; } = "";
    [Required(ErrorMessage = "Podaj adres e-mail."), EmailAddress(ErrorMessage = "Adres e-mail jest nieprawidłowy."), StringLength(256, ErrorMessage = "Najwyżej {1} znaków."), Display(Name = "E-mail")]
    public string Email { get; set; } = "";
    [Display(Name = "Utwórz projekt pokazowy")]
    public bool WithDemo { get; set; } = true;
}

public class UserModel
{
    [Required(ErrorMessage = "Podaj imię i nazwisko."), StringLength(120, ErrorMessage = "Najwyżej {1} znaków."), Display(Name = "Imię i nazwisko")]
    public string DisplayName { get; set; } = "";
    [Required(ErrorMessage = "Podaj adres e-mail."), EmailAddress(ErrorMessage = "Adres e-mail jest nieprawidłowy."), StringLength(256, ErrorMessage = "Najwyżej {1} znaków."), Display(Name = "E-mail")]
    public string Email { get; set; } = "";
    [Range(0.5, 24, ErrorMessage = "Podaj od 0,5 do 24 godzin."), Display(Name = "Godziny pracy dziennie")]
    public double HoursPerDay { get; set; } = 8;
    [Display(Name = "Administrator systemu")]
    public bool IsAdmin { get; set; }
}

public sealed record UsersPage(List<AppUser> Users, List<CompanyDayOff> DaysOff, Guid CurrentUserId);

// ---------- Projekty ----------

public class ProjectModel
{
    [Required(ErrorMessage = "Podaj nazwę."), StringLength(160, ErrorMessage = "Najwyżej {1} znaków."), Display(Name = "Nazwa")]
    public string Name { get; set; } = "";
    [Required(ErrorMessage = "Podaj kod."), RegularExpression("[A-Za-z0-9]{2,12}", ErrorMessage = "Od 2 do 12 liter lub cyfr."), Display(Name = "Kod")]
    public string Code { get; set; } = "";
    [Display(Name = "Opis"), StringLength(4000, ErrorMessage = "Najwyżej {1} znaków.")]
    public string? Description { get; set; }
    [Required(ErrorMessage = "Podaj datę."), Display(Name = "Początek")]
    public DateOnly StartDate { get; set; } = DateOnly.FromDateTime(DateTime.Now);
    [Display(Name = "Termin końcowy")]
    public DateOnly? Deadline { get; set; }
    [Display(Name = "Data stanu")]
    public DateOnly? StatusDate { get; set; }
    [Display(Name = "Priorytet")]
    public Priority Priority { get; set; } = Priority.Normal;
    [Range(0, 999999999, ErrorMessage = "Budżet nie może być ujemny."), Display(Name = "Budżet (zł)")]
    public decimal? Budget { get; set; }
    [Display(Name = "Szablon")]
    public ProjectTemplate Template { get; set; } = ProjectTemplate.Hybrid;

    public ProjectData ToData() => new(Code, Name, Description, StartDate, Deadline, StatusDate, Priority, Budget);
}

public class PhaseModel
{
    public Guid? Id { get; set; }
    public Guid ProjectId { get; set; }
    [Required(ErrorMessage = "Podaj nazwę."), StringLength(120, ErrorMessage = "Najwyżej {1} znaków."), Display(Name = "Nazwa")]
    public string Name { get; set; } = "";
    [Display(Name = "Metodyka")]
    public PhaseMode Mode { get; set; }
    [Range(0, 1000000, ErrorMessage = "Podaj liczbę nieujemną."), Display(Name = "Planowana pracochłonność (h)")]
    public double PlannedEffort { get; set; } = 80;
    [Range(1, 60, ErrorMessage = "Od 1 do 60 dni."), Display(Name = "Długość sprintu (dni robocze)")]
    public int SprintLengthDays { get; set; } = 10;
    [Range(0, 10000, ErrorMessage = "Podaj liczbę nieujemną."), Display(Name = "Zakładana prędkość (pkt na sprint)")]
    public double InitialVelocity { get; set; } = 20;
    [Range(1, 20, ErrorMessage = "Od 1 do 20 sprintów."), Display(Name = "Prędkość licz z ostatnich sprintów")]
    public int VelocityWindow { get; set; } = 3;
    [Display(Name = "Faza kończy się bramką odbioru")]
    public bool HasGate { get; set; } = true;
    [Display(Name = "Bramka blokuje start następnych faz")]
    public bool GateIsBlocking { get; set; } = true;
    [Display(Name = "Kryteria odbioru, każde w osobnym wierszu"), StringLength(4000, ErrorMessage = "Najwyżej {1} znaków.")]
    public string? Criteria { get; set; }
    public bool CanChangeMode { get; set; } = true;

    public PhaseData ToData() => new(Name, Mode, PlannedEffort, SprintLengthDays, InitialVelocity, VelocityWindow, HasGate, GateIsBlocking, Criteria);
}

public sealed record ProjectPage(ProjectGraph Graph, ProjectSummary Summary, List<PhaseForecast> Forecasts, List<ProjectMember> Members, Dictionary<Guid, List<GateCriterion>> Criteria, FilesPanel Files, List<AuditEvent> History);
public sealed record TeamPage(Project Project, List<ProjectMember> Members, List<AppUser> Candidates, List<Phase> AgilePhases, List<PhaseAllocation> Allocations);
public sealed record HistoryPage(List<AuditEvent> Events, int Page, bool HasMore);

// ---------- Praca ----------

public sealed record BoardPage(ProjectGraph Graph, Phase? Phase, Sprint? Sprint, List<WorkItem> Cards, Dictionary<Guid, string> EpicNames, string? Query, Guid? UserId, List<ProjectMember> Members);
public sealed record SprintsPage(ProjectGraph Graph, Phase? Phase, PhaseForecast? Forecast, List<WorkItem> Epics, Sprint? Planned, Sprint? Active, List<Sprint> Closed, string ChartJson);
public sealed record CardPage(WorkItem Item, ProjectRole Role, bool IsOpen, bool IsSummary, List<WorkItem> Epics, List<BoardColumn> Columns, List<ProjectMember> Members, List<(Dependency Link, WorkItem Other, bool Incoming)> Links, List<(WorkItemLink Link, WorkItem Other, bool Incoming)> Related, FilesPanel Files, List<AuditEvent> History, List<CostItem> Costs);
public sealed record FilesPanel(Guid ProjectId, Guid? ItemId, List<Attachment> Files, bool CanEdit, bool IsManager, Guid UserId);
public sealed record WorkloadPage(Workload Load, DateOnly From, int Weeks, List<Absence> Absences, Guid? ProjectId, List<Project> Projects);

// ---------- Koszty i ryzyka ----------

public sealed record CostsPage(CostReport Report, List<CatalogItem> Catalog, List<CatalogKit> Kits, Guid? ItemId, Guid? EditId, string ChartJson);
public sealed record RisksPage(CostReport Report, List<ProjectMember> Members, Risk? Editing, string ChartJson);
public sealed record CatalogPage(List<CatalogItem> Items, List<CatalogKit> Kits, bool CanEdit, string Tab, string? Query, bool Archived, CatalogItem? Editing, ImportResult? Import);
