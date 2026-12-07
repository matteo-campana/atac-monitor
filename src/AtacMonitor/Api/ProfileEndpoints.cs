// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Security.Claims;
using AtacMonitor.Data;
using AtacMonitor.Gtfs;
using AtacMonitor.Realtime;
using Microsoft.EntityFrameworkCore;

namespace AtacMonitor.Api;

public sealed record ProfileDto(int Id, string Name, IReadOnlyList<RouteSummary> Lines, IReadOnlyList<StopSummary> Stops);

public sealed record NameRequest(string Name);

public sealed record IdRequest(string Id);

public sealed record ProfileMap(IReadOnlyList<RouteDetail> Routes, IReadOnlyList<StopSummary> Stops);

public static class ProfileEndpoints
{
    private const int MaxProfiles = 20;
    private const int MaxLinesPerProfile = 30;
    private const int MaxStopsPerProfile = 50;

    public static void MapProfileEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/profiles").RequireAuthorization();

        group.MapGet("/", async (ClaimsPrincipal user, AppDbContext db, GtfsStore store) =>
        {
            var gtfs = GtfsEndpoints.Require(store);
            var userId = UserId(user);
            var profiles = await db.Profiles.AsNoTracking()
                .Where(p => p.UserId == userId)
                .Include(p => p.Lines).Include(p => p.Stops)
                .OrderBy(p => p.SortOrder).ThenBy(p => p.Id)
                .ToListAsync();
            return Results.Ok(profiles.Select(p => ToDto(gtfs, p)));
        });

        group.MapPost("/", async (NameRequest req, ClaimsPrincipal user, AppDbContext db) =>
        {
            var name = CleanName(req.Name);
            if (name is null) return Problem("Inserisci un nome per il profilo.");
            var userId = UserId(user);
            var count = await db.Profiles.CountAsync(p => p.UserId == userId);
            if (count >= MaxProfiles) return Problem($"Puoi avere al massimo {MaxProfiles} profili.");
            var profile = new Profile { UserId = userId, Name = name, SortOrder = count };
            db.Profiles.Add(profile);
            await db.SaveChangesAsync();
            return Results.Ok(new ProfileDto(profile.Id, profile.Name, [], []));
        });

        group.MapPut("/{id:int}", async (int id, NameRequest req, ClaimsPrincipal user, AppDbContext db) =>
        {
            var profile = await Find(db, user, id);
            if (profile is null) return Results.NotFound();
            var name = CleanName(req.Name);
            if (name is null) return Problem("Inserisci un nome per il profilo.");
            profile.Name = name;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        group.MapDelete("/{id:int}", async (int id, ClaimsPrincipal user, AppDbContext db, RealtimeService realtime) =>
        {
            var profile = await Find(db, user, id);
            if (profile is null) return Results.NotFound();
            db.Profiles.Remove(profile);
            await db.SaveChangesAsync();
            realtime.FollowedRoutesChanged();
            return Results.NoContent();
        });

        group.MapPost("/{id:int}/lines", async (int id, IdRequest req, ClaimsPrincipal user, AppDbContext db, GtfsStore store, RealtimeService realtime) =>
        {
            var gtfs = GtfsEndpoints.Require(store);
            if (!gtfs.RouteIndex.ContainsKey(req.Id)) return Problem("Linea non trovata.");
            var profile = await Find(db, user, id, includeLines: true);
            if (profile is null) return Results.NotFound();
            if (profile.Lines.Any(l => l.RouteId == req.Id)) return Results.NoContent();
            if (profile.Lines.Count >= MaxLinesPerProfile) return Problem($"Al massimo {MaxLinesPerProfile} linee per profilo.");
            profile.Lines.Add(new ProfileLine { RouteId = req.Id });
            await db.SaveChangesAsync();
            realtime.FollowedRoutesChanged();
            return Results.NoContent();
        });

        group.MapDelete("/{id:int}/lines/{routeId}", async (int id, string routeId, ClaimsPrincipal user, AppDbContext db, RealtimeService realtime) =>
        {
            var profile = await Find(db, user, id);
            if (profile is null) return Results.NotFound();
            await db.ProfileLines.Where(l => l.ProfileId == id && l.RouteId == routeId).ExecuteDeleteAsync();
            realtime.FollowedRoutesChanged();
            return Results.NoContent();
        });

        group.MapPost("/{id:int}/stops", async (int id, IdRequest req, ClaimsPrincipal user, AppDbContext db, GtfsStore store) =>
        {
            var gtfs = GtfsEndpoints.Require(store);
            if (!gtfs.StopIndex.ContainsKey(req.Id)) return Problem("Fermata non trovata.");
            var profile = await Find(db, user, id, includeStops: true);
            if (profile is null) return Results.NotFound();
            if (profile.Stops.Any(s => s.StopId == req.Id)) return Results.NoContent();
            if (profile.Stops.Count >= MaxStopsPerProfile) return Problem($"Al massimo {MaxStopsPerProfile} fermate per profilo.");
            profile.Stops.Add(new ProfileStop { StopId = req.Id });
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        group.MapDelete("/{id:int}/stops/{stopId}", async (int id, string stopId, ClaimsPrincipal user, AppDbContext db) =>
        {
            var profile = await Find(db, user, id);
            if (profile is null) return Results.NotFound();
            await db.ProfileStops.Where(s => s.ProfileId == id && s.StopId == stopId).ExecuteDeleteAsync();
            return Results.NoContent();
        });

        // Dati statici per la mappa: tracciati delle linee seguite e tutte le loro fermate.
        group.MapGet("/{id:int}/map", async (int id, ClaimsPrincipal user, AppDbContext db, GtfsStore store) =>
        {
            var gtfs = GtfsEndpoints.Require(store);
            var profile = await Find(db, user, id, includeLines: true, includeStops: true);
            if (profile is null) return Results.NotFound();

            var routeIdx = profile.Lines.Where(l => gtfs.RouteIndex.ContainsKey(l.RouteId)).Select(l => gtfs.RouteIndex[l.RouteId]).ToList();
            var stopSet = new SortedSet<int>();
            foreach (var r in routeIdx)
                foreach (var p in gtfs.PatternsByRoute[r])
                    stopSet.UnionWith(gtfs.Patterns[p].Stops);
            foreach (var s in profile.Stops)
                if (gtfs.StopIndex.TryGetValue(s.StopId, out var si)) stopSet.Add(si);

            return Results.Ok(new ProfileMap(
                routeIdx.Select(r => GtfsEndpoints.Detail(gtfs, r)).ToList(),
                stopSet.Select(s => GtfsEndpoints.StopDto(gtfs, s)).ToList()));
        });

        // Stato in tempo reale: bus delle linee seguite e arrivi alla fermata scelta.
        group.MapGet("/{id:int}/live", async (int id, string? stop, int? interval, bool? refresh, string? client,
            ClaimsPrincipal user, AppDbContext db, GtfsStore store, RealtimeService realtime, ServiceAlertsService alerts,
            LiveBuilder builder, CancellationToken ct) =>
        {
            var gtfs = GtfsEndpoints.Require(store);
            var profile = await Find(db, user, id, includeLines: true);
            if (profile is null) return Results.NotFound();

            realtime.Touch($"{UserId(user)}:{client ?? "web"}", interval ?? 30);
            if (refresh == true || realtime.LastFetch is null)
                await realtime.RefreshNowAsync(ct);
            await alerts.EnsureLoadedAsync(ct);

            return Results.Ok(builder.Build(gtfs, profile.Lines.Select(l => l.RouteId).ToList(), stop, DateTimeOffset.UtcNow));
        });
    }

    private static async Task<Profile?> Find(AppDbContext db, ClaimsPrincipal user, int id, bool includeLines = false, bool includeStops = false)
    {
        var userId = UserId(user);
        IQueryable<Profile> query = db.Profiles;
        if (includeLines) query = query.Include(p => p.Lines);
        if (includeStops) query = query.Include(p => p.Stops);
        return await query.FirstOrDefaultAsync(p => p.Id == id && p.UserId == userId);
    }

    private static ProfileDto ToDto(GtfsData gtfs, Profile p) => new(
        p.Id,
        p.Name,
        p.Lines.Where(l => gtfs.RouteIndex.ContainsKey(l.RouteId))
            .Select(l => GtfsEndpoints.Summary(gtfs, gtfs.RouteIndex[l.RouteId]))
            .OrderBy(r => r.Line, NaturalComparer.Instance).ToList(),
        p.Stops.Where(s => gtfs.StopIndex.ContainsKey(s.StopId))
            .Select(s => GtfsEndpoints.StopDto(gtfs, gtfs.StopIndex[s.StopId])).ToList());

    private static string? CleanName(string? name)
    {
        name = name?.Trim();
        return string.IsNullOrEmpty(name) ? null : name.Length > 60 ? name[..60] : name;
    }

    public static string UserId(ClaimsPrincipal user) =>
        user.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new UnauthorizedAccessException();

    public static IResult Problem(string message, int status = 400) =>
        Results.Json(new { error = message }, statusCode: status);
}
