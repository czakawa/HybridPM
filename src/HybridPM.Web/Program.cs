using System.Globalization;
using System.Threading.RateLimiting;
using HybridPM.Core;
using HybridPM.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting.WindowsServices;

var mode = new AppMode(args.Contains(LocalMode.Switch));
if (mode.Local) LocalMode.KeepErrorsVisible();

// Usługa Windows i skrót na pulpicie startują w innym katalogu, dlatego trzeba wskazać katalog programu.
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args, ContentRootPath = mode.Local || WindowsServiceHelpers.IsWindowsService() ? AppContext.BaseDirectory : null
});
builder.Services.AddWindowsService(o => o.ServiceName = "HybridPM"); // poza usługą nic nie zmienia

builder.WebHost.ConfigureKestrel(o =>
{
    o.AddServerHeader = false;
    o.Limits.MaxRequestBodySize = 2 * 1024 * 1024; // większe żądania przyjmuje tylko dodawanie plików
});

// ---------- Dane ----------
var data = DataFolder.Open(builder.Configuration, builder.Environment, mode);
builder.Configuration.AddJsonFile(data.Settings, optional: true);
using var localMode = mode.Local ? LocalMode.TryStart(data) : null;
if (mode.Local && localMode is null) return; // już działa
if (localMode is not null)
{
    builder.WebHost.UseUrls(localMode.Url);
    builder.Configuration["AllowedHosts"] = "localhost"; // obca strona nie podszyje się pod adres aplikacji
}
builder.Services.AddSingleton(mode);
builder.Services.AddDbContext<AppDbContext>(options => options.UseSqlite($"Data Source={data.Database}"));

// ---------- Logowanie ----------
builder.Services.AddIdentityCore<AppUser>(o =>
    {
        o.User.RequireUniqueEmail = true;
        o.Password.RequiredLength = 10;
        o.Password.RequireNonAlphanumeric = false;
        o.Password.RequireUppercase = false;
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    })
    .AddUserStore<AppUserStore>()
    .AddPasswordValidator<PasswordRules>()
    .AddErrorDescriber<PolishIdentityErrors>()
    .AddClaimsPrincipalFactory<AppClaimsFactory>()
    .AddSignInManager<AppSignInManager>()
    .AddDefaultTokenProviders();
builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
builder.Services.ConfigureApplicationCookie(o =>
{
    o.LoginPath = "/Account/Login";
    o.AccessDeniedPath = "/Account/Denied";
    o.Cookie.Name = "hybridpm";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.ExpireTimeSpan = mode.Local ? TimeSpan.FromDays(30) : TimeSpan.FromHours(10);
});
builder.Services.Configure<PasswordHasherOptions>(o => o.IterationCount = 220_000); // PBKDF2-HMAC-SHA512, zalecenie OWASP
// Zablokowane konto traci dostęp najpóźniej po minucie.
builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(1));
builder.Services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromDays(3));
// Klucze na dysku: restart serwera nie wylogowuje osób i nie unieważnia linków do hasła.
var protection = builder.Services.AddDataProtection().SetApplicationName("HybridPM").PersistKeysToFileSystem(new DirectoryInfo(data.Keys));
if (OperatingSystem.IsWindows()) protection.ProtectKeysWithDpapi(protectToLocalMachine: !mode.Local);
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build()) // domyślnie brak dostępu
    .AddPolicy("Admin", p => p.RequireClaim(AppClaimsFactory.AdminClaim, "true"));

// Zgadywanie haseł na wielu kontach z jednego komputera. Pojedyncze konto chroni blokada po 5 próbach.
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("login", context => RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
});

// ---------- Serwisy aplikacji ----------
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();
builder.Services.AddScoped<AccessService>();
builder.Services.AddScoped<AuditLog>();
builder.Services.AddScoped<PlanningService>();
builder.Services.AddScoped<ProjectService>();
builder.Services.AddScoped<WorkItemService>();
builder.Services.AddScoped<SprintService>();
builder.Services.AddScoped<ResourceService>();
builder.Services.AddScoped<ReportService>();
builder.Services.AddScoped<CatalogService>();
builder.Services.AddScoped<CostService>();
builder.Services.AddScoped<ProjectReportService>();
builder.Services.AddScoped<DemoSeeder>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<AttachmentService>();
builder.Services.AddScoped<PersonalDataService>();
builder.Services.AddSingleton(new FileStorage(data.Uploads));
builder.Services.AddHostedService<ReminderWorker>();
builder.Services.AddSingleton(new BackupStorage(data.Backups, builder.Configuration.GetValue("Backup:Keep", 14)));
builder.Services.AddScoped<BackupService>();
if (!builder.Environment.IsDevelopment()) builder.Services.AddHostedService<BackupWorker>();

builder.Services.AddControllersWithViews(o =>
{
    o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
    o.Filters.Add<DomainErrorFilter>();
    o.ModelBinderProviders.Insert(0, new NumberBinderProvider());
    PolishBinding.Apply(o.ModelBindingMessageProvider);
});
builder.Services.AddAntiforgery(o => o.HeaderName = "X-CSRF-TOKEN");

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var database = scope.ServiceProvider.GetRequiredService<AppDbContext>().Database;
    if (!database.GetMigrations().Any())
        throw new InvalidOperationException("Brak migracji bazy. W konsoli menedżera pakietów wpisz: Add-Migration Start -Project HybridPM.Core -StartupProject HybridPM.Web");
    if (File.Exists(data.Database) && database.GetPendingMigrations().Any()) // nowa wersja programu: najpierw kopia
        await scope.ServiceProvider.GetRequiredService<BackupService>().CreateAsync(DateTime.Now);
    try { database.Migrate(); } // tworzy bazę albo aktualizuje ją z zachowaniem danych
    catch (InvalidOperationException e) when (e.Message.Contains("PendingModelChangesWarning"))
    {
        throw new InvalidOperationException("Model danych zmienił się od ostatniej migracji. W konsoli menedżera pakietów wpisz: " +
            "Add-Migration NazwaZmiany -Project HybridPM.Core -StartupProject HybridPM.Web", e);
    }
    database.ExecuteSqlRaw("PRAGMA journal_mode=WAL"); // odczyty nie czekają na zapis, także po odtworzeniu kopii
}

var polish = CultureInfo.GetCultureInfo("pl-PL");
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new(polish), SupportedCultures = [polish], SupportedUICultures = [polish], RequestCultureProviders = []
});

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Dashboard/Error");
    app.UseHsts();
}
app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;
    headers.XContentTypeOptions = "nosniff";
    headers.XFrameOptions = "DENY";
    headers["Referrer-Policy"] = "same-origin";
    if (!app.Environment.IsDevelopment()) // w trybie deweloperskim Visual Studio wstrzykuje własne skrypty
        headers.ContentSecurityPolicy = "default-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self' data:; frame-ancestors 'none'; base-uri 'self'; form-action 'self'; object-src 'none'";
    // Dane projektów nie zostają w pamięci podręcznej przeglądarki na wspólnym komputerze.
    context.Response.OnStarting(() =>
    {
        if (context.User.Identity?.IsAuthenticated == true && headers.CacheControl.Count == 0) headers.CacheControl = "no-store";
        return Task.CompletedTask;
    });
    await next();
});
app.UseStatusCodePagesWithReExecute("/Dashboard/Status/{0}");
app.UseHttpsRedirection();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapStaticAssets().AllowAnonymous();
app.MapControllerRoute("default", "{controller=Dashboard}/{action=Index}/{id?}").WithStaticAssets();
if (localMode is not null) app.Lifetime.ApplicationStarted.Register(localMode.Announce);
app.Run();
