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

namespace AtacMonitor.Api;

public sealed record CreateInviteRequest(string? Note, int? Days);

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

        group.MapGet("/users", async (AppDbContext db) =>
            Results.Ok(await db.Users.AsNoTracking()
                .OrderBy(u => u.CreatedAt)
                .Select(u => new { u.Id, u.Email, u.IsAdmin, u.CreatedAt, Profiles = u.Profiles.Count })
                .ToListAsync()));

        group.MapDelete("/users/{id}", async (string id, ClaimsPrincipal principal, UserManager<AppUser> users, RealtimeService realtime) =>
        {
            if (id == ProfileEndpoints.UserId(principal)) return ProfileEndpoints.Problem("Non puoi eliminare il tuo account.");
            var user = await users.FindByIdAsync(id);
            if (user is null) return Results.NotFound();
            await users.DeleteAsync(user);
            realtime.FollowedRoutesChanged();
            return Results.NoContent();
        });

        group.MapPost("/users/{id}/reset-password", async (string id, UserManager<AppUser> users) =>
        {
            var user = await users.FindByIdAsync(id);
            if (user is null) return Results.NotFound();
            var password = "Bus-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(5)).ToLowerInvariant();
            var token = await users.GeneratePasswordResetTokenAsync(user);
            var result = await users.ResetPasswordAsync(user, token, password);
            if (!result.Succeeded) return ProfileEndpoints.Problem(AuthEndpoints.Describe(result));
            await users.UpdateSecurityStampAsync(user); // disconnette le sessioni aperte
            return Results.Ok(new { password });
        });

        group.MapGet("/status", async (GtfsStore store, RealtimeService realtime, TravelTimeModel model, VehicleTracker tracker, AppDbContext db) =>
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
                History = new
                {
                    Observations = await db.SegmentObservations.LongCountAsync(),
                    Segments = model.SegmentCount,
                    RecordedSinceStart = realtime.SamplesRecorded,
                },
                ServerTime = RomeClock.ToLocal(DateTimeOffset.UtcNow).ToString("dd/MM/yyyy HH:mm:ss"),
            });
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
