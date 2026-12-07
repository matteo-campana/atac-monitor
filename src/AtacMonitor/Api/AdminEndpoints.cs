// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Security.Claims;
using System.Security.Cryptography;
using AtacMonitor.Data;
using AtacMonitor.Eta;
using AtacMonitor.Gtfs;
using AtacMonitor.Mail;
using AtacMonitor.Realtime;
using AtacMonitor.Time;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AtacMonitor.Api;

public sealed record CreateInviteRequest(string? Note, int? Days, int? MaxUses, string? Email, string? MailingList);
public sealed record SetAdminRequest(bool IsAdmin);

/// <summary>Regole sui permessi di amministratore, separate dagli endpoint per poterle testare.</summary>
public static class AdminRules
{
    /// <summary>Motivo per cui il cambio non è permesso, oppure null se si può fare.</summary>
    public static string? CheckSetAdmin(bool self, bool currentlyAdmin, bool makeAdmin, int adminCount)
    {
        if (currentlyAdmin == makeAdmin) return null; // niente da cambiare
        if (self && !makeAdmin) return "Non puoi togliere i permessi di amministratore a te stesso.";
        if (!makeAdmin && adminCount <= 1) return "Deve restare almeno un amministratore.";
        return null;
    }

    /// <summary>Motivo per cui l'account non si può eliminare, oppure null.</summary>
    public static string? CheckDelete(bool self, bool targetIsAdmin)
    {
        if (self) return "Non puoi eliminare il tuo account.";
        if (targetIsAdmin) return "Togli prima i permessi di amministratore a questo account.";
        return null;
    }
}

public static class AdminEndpoints
{
    public const string Policy = "admin";

    public static void MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin").RequireAuthorization(Policy);

        group.MapGet("/invites", async (HttpContext ctx, AppDbContext db, IOptions<AppOptions> options) =>
        {
            var invites = await db.Invites.AsNoTracking().Include(i => i.Redemptions).ToListAsync();
            var userIds = invites.SelectMany(i => i.Redemptions.Select(r => r.UserId)).Concat(invites.Select(i => i.CreatedById)).Distinct().ToList();
            var emails = await db.Users.Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Email);
            var baseUrl = BaseUrl(ctx, options.Value);
            var now = DateTime.UtcNow;
            return Results.Ok(invites.OrderByDescending(i => i.CreatedAt).Select(i => new
            {
                i.Code,
                Link = InviteEmail.Link(baseUrl, i.Code),
                i.Note,
                i.CreatedAt,
                CreatedBy = emails.GetValueOrDefault(i.CreatedById),
                i.ExpiresAt,
                i.MaxUses,
                i.UseCount,
                i.Email,
                i.MailingList,
                i.RevokedAt,
                i.EmailSentAt,
                i.EmailError,
                Status = InviteRules.Status(i, now).ToString().ToLowerInvariant(),
                Redemptions = i.Redemptions.OrderBy(r => r.RedeemedAt).Select(r => new
                {
                    r.Email,
                    r.RedeemedAt,
                    // L'account potrebbe essere stato eliminato o aver cambiato email.
                    AccountEmail = emails.GetValueOrDefault(r.UserId),
                    AccountDeleted = !emails.ContainsKey(r.UserId),
                }),
            }));
        });

        group.MapPost("/invites", async (CreateInviteRequest req, HttpContext ctx, ClaimsPrincipal user, AppDbContext db,
            MailgunClient mail, IOptions<AppOptions> options, CancellationToken ct) =>
        {
            var error = InviteRules.Validate(req.Days, req.MaxUses, req.Email, req.MailingList, req.Note, mail.Settings is not null, out var draft);
            if (error is not null) return ProfileEndpoints.Problem(error);
            if (draft.Email is { } email && await db.Users.AnyAsync(u => u.NormalizedEmail == email.ToUpperInvariant(), ct))
                return ProfileEndpoints.Problem("Esiste già un account con questa email.");

            var invite = new Invite
            {
                Code = AuthEndpoints.NewInviteCode(),
                CreatedById = ProfileEndpoints.UserId(user),
                ExpiresAt = DateTime.UtcNow.AddDays(draft.Days),
                Note = draft.Note,
                MaxUses = draft.MaxUses,
                Email = draft.Email,
                MailingList = draft.MailingList,
            };
            db.Invites.Add(invite);
            await db.SaveChangesAsync(ct);

            // L'invito resta valido anche se l'email non parte: si può reinviare o copiare il link.
            string? emailError = null;
            if (invite.Email is not null || invite.MailingList is not null)
                emailError = await SendInviteAsync(invite, BaseUrl(ctx, options.Value), db, mail, ct);
            return Results.Ok(new { invite.Code, Link = InviteEmail.Link(BaseUrl(ctx, options.Value), invite.Code), invite.ExpiresAt, invite.EmailSentAt, EmailError = emailError });
        });

        group.MapPost("/invites/{code}/send", async (string code, HttpContext ctx, AppDbContext db, MailgunClient mail,
            IOptions<AppOptions> options, CancellationToken ct) =>
        {
            var invite = await db.Invites.FirstOrDefaultAsync(i => i.Code == code, ct);
            if (invite is null) return Results.NotFound();
            if (invite.Email is null && invite.MailingList is null) return ProfileEndpoints.Problem("Questo invito non ha un indirizzo email a cui inviarlo.");
            if (InviteRules.Status(invite, DateTime.UtcNow) != InviteStatus.Attivo) return ProfileEndpoints.Problem("L'invito non è più valido: creane uno nuovo.");
            if (mail.Settings is null) return ProfileEndpoints.Problem("Invio email non configurato: imposta MAILGUN_API_KEY e MAILGUN_DOMAIN.");
            var error = await SendInviteAsync(invite, BaseUrl(ctx, options.Value), db, mail, ct);
            return error is null ? Results.Ok(new { invite.EmailSentAt }) : ProfileEndpoints.Problem(error, 502);
        });

        // Un invito mai usato si elimina; uno già usato si disattiva, così resta l'elenco di chi si è registrato.
        group.MapDelete("/invites/{code}", async (string code, AppDbContext db) =>
        {
            var invite = await db.Invites.FirstOrDefaultAsync(i => i.Code == code);
            if (invite is null) return Results.NoContent();
            if (invite.UseCount == 0) db.Invites.Remove(invite);
            else invite.RevokedAt ??= DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(new { Deleted = invite.UseCount == 0 });
        });

        group.MapGet("/mail", (HttpContext ctx, MailgunClient mail, IOptions<AppOptions> options) =>
        {
            var settings = mail.Settings;
            return Results.Ok(new
            {
                Enabled = settings is not null,
                settings?.Domain,
                Region = settings?.Region.ToUpperInvariant(),
                From = settings?.Sender,
                PasswordReset = AuthEndpoints.PasswordResetBaseUrl(options.Value, mail) is not null,
                BaseUrl = BaseUrl(ctx, options.Value),
                PublicUrlConfigured = options.Value.PublicBaseUrl is not null,
            });
        });

        group.MapGet("/mail/lists", async (MailgunClient mail, CancellationToken ct) =>
        {
            if (mail.Settings is null) return Results.Ok(Array.Empty<MailingListInfo>());
            try { return Results.Ok(await mail.GetMailingListsAsync(ct)); }
            catch (MailException ex) { return ProfileEndpoints.Problem(ex.Message, 502); }
        });

        group.MapPost("/mail/test", async (HttpContext ctx, ClaimsPrincipal principal, UserManager<AppUser> users, MailgunClient mail,
            IOptions<AppOptions> options, CancellationToken ct) =>
        {
            var me = await users.GetUserAsync(principal);
            if (me?.Email is null) return Results.Unauthorized();
            try { await mail.SendAsync(InviteEmail.Test(me.Email, BaseUrl(ctx, options.Value)), ct); }
            catch (MailException ex) { return ProfileEndpoints.Problem(ex.Message, 502); }
            return Results.Ok(new { To = me.Email });
        });

        group.MapGet("/users", async (ClaimsPrincipal principal, AppDbContext db) =>
        {
            var me = ProfileEndpoints.UserId(principal);
            var invitedWith = (await db.InviteRedemptions.AsNoTracking().Select(r => new { r.UserId, r.InviteCode }).ToListAsync())
                .GroupBy(r => r.UserId).ToDictionary(g => g.Key, g => g.First().InviteCode);
            var users = await db.Users.AsNoTracking()
                .OrderBy(u => u.CreatedAt)
                .Select(u => new { u.Id, u.Email, u.IsAdmin, u.CreatedAt, Profiles = u.Profiles.Count, IsMe = u.Id == me })
                .ToListAsync();
            return Results.Ok(users.Select(u => new
            {
                u.Id,
                u.Email,
                u.IsAdmin,
                u.CreatedAt,
                u.Profiles,
                u.IsMe,
                InvitedWith = invitedWith.GetValueOrDefault(u.Id),
            }));
        });

        // Rende amministratore un utente o gli toglie i permessi. Il cookie si aggiorna entro un minuto
        // (vedi SecurityStampValidatorOptions in Program.cs), senza disconnettere la persona.
        group.MapPost("/users/{id}/admin", async (string id, SetAdminRequest req, ClaimsPrincipal principal,
            UserManager<AppUser> users, AppDbContext db, IOptions<AppOptions> options) =>
        {
            var user = await users.FindByIdAsync(id);
            if (user is null) return Results.NotFound();
            var adminCount = await db.Users.CountAsync(u => u.IsAdmin);
            var error = AdminRules.CheckSetAdmin(id == ProfileEndpoints.UserId(principal), user.IsAdmin, req.IsAdmin, adminCount);
            if (error is not null) return ProfileEndpoints.Problem(error);

            string? warning = null;
            if (user.IsAdmin != req.IsAdmin)
            {
                user.IsAdmin = req.IsAdmin;
                var result = await users.UpdateAsync(user);
                if (!result.Succeeded) return ProfileEndpoints.Problem(AuthEndpoints.Describe(result));
            }
            if (!req.IsAdmin && string.Equals(user.Email, options.Value.AdminEmail?.Trim(), StringComparison.OrdinalIgnoreCase))
                warning = "Questo è l'account di ADMIN_EMAIL: al prossimo riavvio tornerà amministratore.";
            return Results.Ok(new { user.IsAdmin, Warning = warning });
        });

        group.MapDelete("/users/{id}", async (string id, ClaimsPrincipal principal, UserManager<AppUser> users, RealtimeService realtime) =>
        {
            var user = await users.FindByIdAsync(id);
            if (user is null) return Results.NotFound();
            var error = AdminRules.CheckDelete(id == ProfileEndpoints.UserId(principal), user.IsAdmin);
            if (error is not null) return ProfileEndpoints.Problem(error);
            await users.DeleteAsync(user);
            realtime.FollowedRoutesChanged();
            return Results.NoContent();
        });

        group.MapPost("/users/{id}/reset-password", async (string id, ClaimsPrincipal principal, UserManager<AppUser> users) =>
        {
            if (id == ProfileEndpoints.UserId(principal))
                return ProfileEndpoints.Problem("Per la tua password usa \"Cambia password\" nel menu.");
            var user = await users.FindByIdAsync(id);
            if (user is null) return Results.NotFound();
            var password = "Bus-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(5)).ToLowerInvariant();
            var token = await users.GeneratePasswordResetTokenAsync(user);
            var result = await users.ResetPasswordAsync(user, token, password);
            if (!result.Succeeded) return ProfileEndpoints.Problem(AuthEndpoints.Describe(result));
            await users.UpdateSecurityStampAsync(user); // disconnette le sessioni aperte
            return Results.Ok(new { password });
        });

        // Alternativa alla password temporanea: l'utente riceve il link e sceglie lui la nuova password.
        group.MapPost("/users/{id}/send-reset", async (string id, HttpContext ctx, ClaimsPrincipal principal, UserManager<AppUser> users,
            MailgunClient mail, IOptions<AppOptions> options, CancellationToken ct) =>
        {
            if (mail.Settings is null) return ProfileEndpoints.Problem("Invio email non configurato: imposta MAILGUN_API_KEY e MAILGUN_DOMAIN.");
            if (id == ProfileEndpoints.UserId(principal))
                return ProfileEndpoints.Problem("Per la tua password usa \"Cambia password\" nel menu.");
            var user = await users.FindByIdAsync(id);
            if (user?.Email is null) return Results.NotFound();
            try { await mail.SendAsync(await AuthEndpoints.BuildResetEmailAsync(user, users, BaseUrl(ctx, options.Value)), ct); }
            catch (MailException ex) { return ProfileEndpoints.Problem(ex.Message, 502); }
            return Results.Ok(new { To = user.Email });
        });

        group.MapGet("/status", async (GtfsStore store, RealtimeService realtime, TravelTimeModel model, VehicleTracker tracker,
            ServiceAlertsService alerts, AppDbContext db) =>
        {
            var gtfs = store.Current;
            return Results.Ok(new
            {
                Gtfs = new
                {
                    store.Status,
                    ImportedAt = gtfs?.ImportedAt,
                    Routes = gtfs?.Routes.Length,
                    Trips = gtfs?.Trips.Length,
                    Stops = gtfs?.Stops.Length,
                },
                Feed = new
                {
                    realtime.LastFetch,
                    realtime.FeedTimestamp,
                    realtime.NextFetch,
                    realtime.LastError,
                    Vehicles = tracker.Snapshot().Count,
                },
                Alerts = new
                {
                    alerts.Enabled,
                    alerts.LastFetch,
                    alerts.LastError,
                    Active = alerts.Alerts.Count(a => a.IsVisible(DateTimeOffset.UtcNow)),
                },
                History = new
                {
                    Observations = await db.SegmentObservations.LongCountAsync(),
                    Segments = model.SegmentCount,
                    RecordedSinceStart = realtime.SamplesRecorded,
                },
                ServerTime = RomeClock.ToLocal(DateTimeOffset.UtcNow).ToString("dd/MM/yyyy HH:mm:ss"),
            });
        });

        // Accuratezza delle stime negli ultimi giorni (solo stime mostrate nell'app e poi verificate).
        group.MapGet("/accuracy", async (int? days, AppDbContext db, GtfsStore store, EtaAccuracyTracker accuracy) =>
        {
            var span = Math.Clamp(days ?? 7, 1, 90);
            var since = DateTimeOffset.UtcNow.AddDays(-span).ToUnixTimeSeconds();
            var rows = await db.EtaEvaluations.AsNoTracking().Where(e => e.PredictedAt >= since).ToListAsync();
            var gtfs = store.Current;
            var report = AccuracyReportBuilder.Build(span, rows, routeId =>
                gtfs is not null && gtfs.RouteIndex.TryGetValue(routeId, out var r) ? gtfs.Routes[r].ShortName : routeId);
            return Results.Ok(new { report, Pending = accuracy.PendingCount, accuracy.Expired, accuracy.Unreliable });
        });

        group.MapPost("/gtfs/update", (GtfsUpdateService updater, ILoggerFactory logs) =>
        {
            var logger = logs.CreateLogger("Admin");
            _ = Task.Run(async () =>
            {
                try { await updater.UpdateAsync(force: true, CancellationToken.None); }
                catch (Exception ex) { logger.LogError(ex, "Aggiornamento manuale del GTFS fallito"); }
            });
            return Results.Accepted();
        });
    }

    /// <summary>Indirizzo dell'app per i link: PublicUrl se configurato, altrimenti quello della richiesta.</summary>
    internal static string BaseUrl(HttpContext ctx, AppOptions options) =>
        options.PublicBaseUrl ?? $"{ctx.Request.Scheme}://{ctx.Request.Host}{ctx.Request.PathBase}".TrimEnd('/');

    /// <summary>Invia (o reinvia) l'email di un invito e ne salva l'esito. Restituisce l'errore, oppure null.</summary>
    private static async Task<string?> SendInviteAsync(Invite invite, string baseUrl, AppDbContext db, MailgunClient mail, CancellationToken ct)
    {
        var to = invite.Email ?? invite.MailingList!;
        string? error = null;
        try
        {
            await mail.SendAsync(InviteEmail.Build(to, baseUrl, invite.Code, invite.ExpiresAt, personal: invite.Email is not null), ct);
            invite.EmailSentAt = DateTime.UtcNow;
        }
        catch (MailException ex)
        {
            error = ex.Message;
        }
        invite.EmailError = error is null ? null : error[..Math.Min(error.Length, 300)];
        await db.SaveChangesAsync(CancellationToken.None);
        return error;
    }
}
