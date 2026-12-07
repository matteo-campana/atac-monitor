// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Threading.RateLimiting;
using AtacMonitor;
using AtacMonitor.Api;
using AtacMonitor.Data;
using AtacMonitor.Eta;
using AtacMonitor.Gtfs;
using AtacMonitor.Mail;
using AtacMonitor.Map;
using AtacMonitor.Realtime;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using EntityTagHeaderValue = Microsoft.Net.Http.Headers.EntityTagHeaderValue;

// Usato dall'healthcheck di Docker: l'immagine non contiene curl.
if (args is ["--healthcheck"])
{
    var port = (Environment.GetEnvironmentVariable("ASPNETCORE_HTTP_PORTS") ?? "8080").Split(';', ',')[0];
    try
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        var response = await http.GetAsync($"http://127.0.0.1:{port}/healthz");
        return response.IsSuccessStatusCode ? 0 : 1;
    }
    catch
    {
        return 1;
    }
}

// Comando di manutenzione: crea o reimposta l'amministratore (vedi README).
var resetAdmin = args is ["reset-admin", ..];
var builder = WebApplication.CreateBuilder(resetAdmin ? [] : args);

builder.Services.Configure<AppOptions>(builder.Configuration.GetSection(AppOptions.Section));
var options = builder.Configuration.GetSection(AppOptions.Section).Get<AppOptions>() ?? new AppOptions();
Directory.CreateDirectory(options.DataDir);
Directory.CreateDirectory(options.KeysDir);

// --- Dati ---
// SplitQuery: un profilo carica sia Lines sia Stops; con una query unica SQLite
// restituirebbe il prodotto cartesiano delle due collezioni.
builder.Services.AddDbContext<AppDbContext>(o => o.UseSqlite(
    $"Data Source={options.DatabasePath}",
    s => s.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery)));
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(options.KeysDir))
    .SetApplicationName("AtacMonitor");

// --- Login ---
builder.Services
    .AddIdentity<AppUser, IdentityRole>(o =>
    {
        o.Password.RequiredLength = 8;
        o.Password.RequireDigit = false;
        o.Password.RequireLowercase = false;
        o.Password.RequireUppercase = false;
        o.Password.RequireNonAlphanumeric = false;
        o.Password.RequiredUniqueChars = 4;
        o.User.RequireUniqueEmail = true;
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    })
    .AddEntityFrameworkStores<AppDbContext>()
    .AddDefaultTokenProviders()
    .AddClaimsPrincipalFactory<AppClaimsFactory>();

// Token di reset della password (link nell'email): validi un'ora e una sola volta.
builder.Services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = PasswordResetEmail.Lifespan);
builder.Services.AddSingleton<PasswordResetThrottle>();

builder.Services.ConfigureApplicationCookie(o =>
{
    o.Cookie.Name = "atac_auth";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    o.ExpireTimeSpan = TimeSpan.FromDays(60);
    o.SlidingExpiration = true;
    // Le API rispondono 401/403 invece di reindirizzare alla pagina di login.
    o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; };
});
// Ogni minuto il cookie viene confrontato con il database: un cambio di password chiude le altre sessioni
// e un cambio dei permessi di amministratore vale subito, invece che dopo 30 minuti (il default).
builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(1));
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(AdminEndpoints.Policy, p => p.RequireClaim(AppClaimsFactory.AdminClaim, "true"));

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy(AuthEndpoints.RateLimitPolicy, ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
});

// Dietro Nginx Proxy Manager e il tunnel Cloudflare: si fida delle intestazioni X-Forwarded-*.
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
    o.ForwardLimit = null;
});

// --- Servizi dell'app ---
builder.Services.AddHttpClient("gtfs", c =>
{
    c.Timeout = TimeSpan.FromMinutes(10);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("AtacMonitor/1.0");
});
builder.Services.AddHttpClient("realtime", c =>
{
    c.Timeout = TimeSpan.FromSeconds(20);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("AtacMonitor/1.0");
});
builder.Services.AddHttpClient(MailgunClient.HttpClientName, c =>
{
    c.Timeout = TimeSpan.FromSeconds(20);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("AtacMonitor/1.0");
});
builder.Services.AddSingleton<MailgunClient>();
builder.Services.AddSingleton<GtfsStore>();
builder.Services.AddSingleton<GtfsImporter>();
builder.Services.AddSingleton<GtfsUpdateService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<GtfsUpdateService>());
builder.Services.AddSingleton<VehicleTracker>();
builder.Services.AddSingleton<TravelTimeModel>();
builder.Services.AddSingleton<EtaCalculator>();
builder.Services.AddSingleton<EtaAccuracyTracker>();
builder.Services.AddSingleton<RealtimeService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<RealtimeService>());
builder.Services.AddSingleton<ServiceAlertsService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<ServiceAlertsService>());
builder.Services.AddSingleton<LiveBuilder>();
builder.Services.AddSingleton<MapTiles>();
builder.Services.AddSingleton<AddressService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<AddressService>());

builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase);

var app = builder.Build();

if (resetAdmin)
    return await AdminCli.ResetAdminAsync(app.Services, args[1..]);

await InitializeDatabaseAsync(app.Services);

app.UseForwardedHeaders();
// Con Umami attivo lo script e l'invio dei dati vanno autorizzati verso la sua origine.
var umamiSource = options.Umami is { } umamiConfig ? " " + umamiConfig.Origin : "";
var contentSecurityPolicy =
    "default-src 'self'; img-src 'self' data: https://tile.openstreetmap.org https://*.tile.openstreetmap.org; style-src 'self'; " +
    $"script-src 'self'{umamiSource}; connect-src 'self'{umamiSource}; frame-ancestors 'none'";
app.Use(async (ctx, next) =>
{
    var headers = ctx.Response.Headers;
    headers.XContentTypeOptions = "nosniff";
    headers.XFrameOptions = "DENY";
    // Le tile di OpenStreetMap (usate solo se manca la mappa locale) richiedono un Referer:
    // con questa politica il browser manda solo l'origine del sito, mai il percorso.
    headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    headers["Permissions-Policy"] = "geolocation=(self), camera=(), microphone=()";
    headers.ContentSecurityPolicy = contentSecurityPolicy;
    await next();
});

// Errori prevedibili restituiti come JSON leggibile dall'interfaccia.
app.Use(async (ctx, next) =>
{
    try { await next(); }
    catch (GtfsNotReadyException ex) when (!ctx.Response.HasStarted)
    {
        ctx.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        await ctx.Response.WriteAsJsonAsync(new { error = ex.Message, loading = true });
    }
});

app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        // HTML sempre aggiornato; JS e CSS possono restare in cache poco tempo.
        var name = ctx.File.Name;
        ctx.Context.Response.Headers.CacheControl = name.EndsWith(".html") ? "no-cache" : name.Contains("leaflet") ? "public, max-age=604800" : "no-cache";
    },
});

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

// Informazioni sul software (pubbliche): licenza e link al codice sorgente.
app.MapGet("/api/about", (IOptions<AppOptions> o, MailgunClient mail) => Results.Ok(new
{
    Name = "Bus Roma",
    Version = typeof(Program).Assembly.GetName().Version?.ToString(3),
    License = "AGPL-3.0-or-later",
    SourceCodeUrl = Uri.TryCreate(o.Value.SourceCodeUrl, UriKind.Absolute, out var u) && u.Scheme is "https" or "http" ? u.ToString() : null,
    // "Password dimenticata?" si mostra solo se l'istanza sa inviare le email.
    PasswordReset = AuthEndpoints.PasswordResetBaseUrl(o.Value, mail) is not null,
    // Statistiche d'uso: null se spente. Le pagine caricano lo script solo in quel caso.
    Analytics = o.Value.Umami is { } analytics ? new { analytics.ScriptUrl, analytics.WebsiteId } : null,
}));
app.MapGet("/healthz", (GtfsStore store) => Results.Ok(new { status = "ok", gtfsReady = store.IsReady, gtfs = store.Status }));
app.MapGet("/api/map", (MapTiles map) => map.Info()).RequireAuthorization();
// Ricerca indirizzi sui dati della mappa locale: l'indirizzo non viene inviato a servizi esterni.
app.MapGet("/api/geocode", (string q, double? lat, double? lon, AddressService addresses) =>
{
    if (!addresses.Available) return Results.Json(new { error = "Ricerca indirizzi non disponibile: manca la mappa locale." }, statusCode: 404);
    if (addresses.Index is not { } index) return Results.Json(new { error = "Sto preparando l'elenco degli indirizzi, riprova tra qualche secondo.", loading = true }, statusCode: 503);
    return Results.Ok(index.Search(q.Length > 120 ? q[..120] : q, lat, lon));
}).RequireAuthorization();
app.MapGet("/api/geocode/reverse", (double lat, double lon, AddressService addresses) =>
    addresses.Index?.Reverse(lat, lon) is { } result ? Results.Ok(result) : Results.NoContent()).RequireAuthorization();
app.MapGet(MapTiles.Url, (MapTiles map, HttpContext ctx) =>
{
    if (map.FindFile() is not { } path) return Results.NotFound();
    var file = new FileInfo(Path.GetFullPath(path));
    ctx.Response.Headers.CacheControl = "private, max-age=86400";
    // Il browser legge solo i pezzi che servono (richieste HTTP Range).
    return TypedResults.PhysicalFile(file.FullName, "application/octet-stream",
        lastModified: file.LastWriteTimeUtc,
        entityTag: new EntityTagHeaderValue($"\"{file.Length:x}-{file.LastWriteTimeUtc.Ticks:x}\""),
        enableRangeProcessing: true);
}).RequireAuthorization();
app.MapAuthEndpoints();
app.MapGtfsEndpoints();
app.MapProfileEndpoints();
app.MapAdminEndpoints();
app.MapFallback("/api/{**path}", () => Results.NotFound());

await app.RunAsync();
return 0;

static async Task InitializeDatabaseAsync(IServiceProvider services)
{
    await using var scope = services.CreateAsyncScope();
    var sp = scope.ServiceProvider;
    var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger("Startup");
    var db = sp.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();
    // WAL: letture e scritture concorrenti senza bloccarsi a vicenda.
    await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;");

    var options = sp.GetRequiredService<IOptions<AppOptions>>().Value;
    if (string.IsNullOrWhiteSpace(options.SourceCodeUrl))
        logger.LogWarning("Atac__SourceCodeUrl non impostato: la licenza AGPL chiede di indicare dove trovare il codice sorgente.");
    if (options.Umami is null && (!string.IsNullOrWhiteSpace(options.UmamiScriptUrl) || !string.IsNullOrWhiteSpace(options.UmamiWebsiteId)))
        logger.LogWarning("Statistiche Umami spente: servono sia Atac__UmamiScriptUrl (indirizzo http/https dello script) " +
                          "sia Atac__UmamiWebsiteId (id del sito, nel formato xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx).");
    else if (options.Umami is { } umamiOptions)
        logger.LogInformation("Statistiche d'uso attive con Umami ({Origin})", umamiOptions.Origin);
    if (options.Mailgun is { } mailgun)
        logger.LogInformation("Invio email attivo con Mailgun ({Domain}, regione {Region}), mittente {From}",
            mailgun.Domain, mailgun.Region.ToUpperInvariant(), mailgun.Sender);
    else if (!string.IsNullOrWhiteSpace(options.MailgunApiKey) || !string.IsNullOrWhiteSpace(options.MailgunDomain))
        logger.LogWarning("Invio email spento: servono Atac__MailgunApiKey e Atac__MailgunDomain (es. mg.tuodominio.it), " +
                          "Atac__MailgunRegion \"eu\" o \"us\" e, se impostato, un Atac__MailFrom valido (es. Bus Roma <inviti@tuodominio.it>).");
    if (options.Mailgun is not null && options.PublicBaseUrl is null)
        logger.LogWarning("\"Password dimenticata\" spento: per i link di reset serve Atac__PublicUrl (es. https://bus.tuodominio.it).");
    if (!string.IsNullOrWhiteSpace(options.PublicUrl) && options.PublicBaseUrl is null)
        logger.LogWarning("Atac__PublicUrl non valido ({PublicUrl}): serve un indirizzo come https://bus.tuodominio.it", options.PublicUrl);
    if (string.IsNullOrWhiteSpace(options.AdminEmail) || string.IsNullOrWhiteSpace(options.AdminPassword))
    {
        if (!await db.Users.AnyAsync(u => u.IsAdmin))
            logger.LogWarning("Nessun amministratore: imposta Atac__AdminEmail e Atac__AdminPassword per crearne uno.");
        return;
    }

    var users = sp.GetRequiredService<UserManager<AppUser>>();
    var email = options.AdminEmail.Trim();
    var admin = await users.FindByEmailAsync(email);
    if (admin is null)
    {
        admin = new AppUser { UserName = email, Email = email, EmailConfirmed = true, IsAdmin = true };
        var result = await users.CreateAsync(admin, options.AdminPassword);
        if (!result.Succeeded)
        {
            logger.LogError(
                "Creazione dell'amministratore {Email} fallita: {Errors} Correggi ADMIN_PASSWORD nel .env e riavvia, " +
                "oppure usa: docker exec -it atac-monitor dotnet AtacMonitor.dll reset-admin",
                email, AuthEndpoints.Describe(result));
            return;
        }
        db.Profiles.Add(new Profile { UserId = admin.Id, Name = "Il mio profilo" });
        await db.SaveChangesAsync();
        logger.LogInformation("Amministratore {Email} creato", email);
    }
    else
    {
        if (!admin.IsAdmin)
        {
            admin.IsAdmin = true;
            await users.UpdateAsync(admin);
        }
        // Il .env vale solo per la creazione: se la password non corrisponde, lo si dice chiaramente.
        if (!await users.CheckPasswordAsync(admin, options.AdminPassword))
            logger.LogWarning(
                "L'amministratore {Email} esiste già e la sua password NON è quella di ADMIN_PASSWORD: il .env viene usato " +
                "solo al primo avvio. Per reimpostarla: docker exec -it atac-monitor dotnet AtacMonitor.dll reset-admin",
                email);
    }
}

public partial class Program;
