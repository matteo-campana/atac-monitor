// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Security.Claims;
using System.Security.Cryptography;
using AtacMonitor.Data;
using AtacMonitor.Eta;
using AtacMonitor.Gtfs;
using AtacMonitor.Realtime;
using AtacMonitor.Time;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AtacMonitor.Api;

public sealed record CreateInviteRequest(string? Note, int? Days);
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

        group.MapGet("/invites", async (AppDbContext db) =>
        {
            var invites = await db.Invites.AsNoTracking().ToListAsync();
            var userIds = invites.Where(i => i.UsedById != null).Select(i => i.UsedById!).ToList();
            var emails = await db.Users.Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Email);
            return Results.Ok(invites.OrderByDescending(i => i.CreatedAt).Select(i => new
            {
                i.Code,
                i.Note,
                i.CreatedAt,
                i.ExpiresAt,
                i.UsedAt,
                UsedBy = i.UsedById is null ? null : emails.GetValueOrDefault(i.UsedById),
                Expired = i.UsedAt is null && i.ExpiresAt < DateTime.UtcNow,
            }));
        });

        group.MapPost("/invites", async (CreateInviteRequest req, ClaimsPrincipal user, AppDbContext db) =>
        {
            var invite = new Invite
            {
                Code = AuthEndpoints.NewInviteCode(),
                CreatedById = ProfileEndpoints.UserId(user),
                ExpiresAt = DateTime.UtcNow.AddDays(Math.Clamp(req.Days ?? 7, 1, 90)),
                Note = req.Note?.Trim() is { Length: > 0 } note ? note[..Math.Min(note.Length, 100)] : null,
            };
            db.Invites.Add(invite);
            await db.SaveChangesAsync();
            return Results.Ok(new { invite.Code, invite.ExpiresAt });
        });

        group.MapDelete("/invites/{code}", async (string code, AppDbContext db) =>
        {
            await db.Invites.Where(i => i.Code == code && i.UsedAt == null).ExecuteDeleteAsync();
            return Results.NoContent();
        });

        group.MapGet("/users", async (ClaimsPrincipal principal, AppDbContext db) =>
        {
            var me = ProfileEndpoints.UserId(principal);
            return Results.Ok(await db.Users.AsNoTracking()
                .OrderBy(u => u.CreatedAt)
                .Select(u => new { u.Id, u.Email, u.IsAdmin, u.CreatedAt, Profiles = u.Profiles.Count, IsMe = u.Id == me })
                .ToListAsync());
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
}
