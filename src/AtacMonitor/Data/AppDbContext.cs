// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace AtacMonitor.Data;

public sealed class AppUser : IdentityUser
{
    public bool IsAdmin { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<Profile> Profiles { get; set; } = [];
}

/// <summary>Un insieme di linee e fermate preferite (es. "Casa → Lavoro").</summary>
public sealed class Profile
{
    public int Id { get; set; }
    public required string UserId { get; set; }
    public required string Name { get; set; }
    public int SortOrder { get; set; }
    public List<ProfileLine> Lines { get; set; } = [];
    public List<ProfileStop> Stops { get; set; } = [];
}

public sealed class ProfileLine
{
    public int Id { get; set; }
    public int ProfileId { get; set; }
    public required string RouteId { get; set; }
}

public sealed class ProfileStop
{
    public int Id { get; set; }
    public int ProfileId { get; set; }
    public required string StopId { get; set; }
}

/// <summary>
/// Invito alla registrazione. Con MaxUses = 1 è personale (e, se ha un'email, vale solo per quell'indirizzo);
/// con MaxUses &gt; 1 è un link valido per più persone, eventualmente inviato a una mailing list.
/// </summary>
public sealed class Invite
{
    public required string Code { get; set; }
    public required string CreatedById { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; }
    public string? Note { get; set; }
    /// <summary>Quante persone possono registrarsi con questo invito.</summary>
    public int MaxUses { get; set; } = 1;
    /// <summary>Quante si sono già registrate (aggiornato in modo atomico alla registrazione).</summary>
    public int UseCount { get; set; }
    /// <summary>Invito personale inviato per email: ci si può registrare solo con questo indirizzo.</summary>
    public string? Email { get; set; }
    /// <summary>Indirizzo della mailing list (Mailgun) a cui è stato inviato il link.</summary>
    public string? MailingList { get; set; }
    public DateTime? RevokedAt { get; set; }
    public DateTime? EmailSentAt { get; set; }
    /// <summary>Ultimo errore di invio dell'email, se l'invio non è riuscito.</summary>
    public string? EmailError { get; set; }
    public List<InviteRedemption> Redemptions { get; set; } = [];
}

/// <summary>Registrazione avvenuta con un invito. L'email resta anche se l'account viene eliminato.</summary>
public sealed class InviteRedemption
{
    public long Id { get; set; }
    public required string InviteCode { get; set; }
    public required string UserId { get; set; }
    public required string Email { get; set; }
    public DateTime RedeemedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Tempo reale misurato tra la partenza da una fermata e la partenza dalla successiva.</summary>
public sealed class SegmentObservation
{
    public long Id { get; set; }
    public required string FromStopId { get; set; }
    public required string ToStopId { get; set; }
    public required string RouteId { get; set; }
    /// <summary>Secondi Unix della partenza dalla prima fermata.</summary>
    public long DepartedAt { get; set; }
    public byte DayType { get; set; }
    public byte Hour { get; set; }
    public float Seconds { get; set; }
}

/// <summary>Confronto tra una stima d'arrivo mostrata nell'app e il passaggio reale del bus.</summary>
public sealed class EtaEvaluation
{
    public long Id { get; set; }
    public required string RouteId { get; set; }
    public required string StopId { get; set; }
    /// <summary>Secondi Unix del momento in cui la stima è stata mostrata.</summary>
    public long PredictedAt { get; set; }
    /// <summary>Quanto mancava all'arrivo secondo la stima, in secondi.</summary>
    public int HorizonSec { get; set; }
    /// <summary>Arrivo reale meno arrivo stimato: positivo se il bus è arrivato più tardi del previsto.</summary>
    public float ErrorSec { get; set; }
    /// <summary>L'arrivo reale è caduto nell'intervallo mostrato ("5–10 min").</summary>
    public bool InInterval { get; set; }
    /// <summary>Stima su un bus in viaggio (true) o su una corsa non ancora partita, da orario (false).</summary>
    public bool Live { get; set; }
    public byte DayType { get; set; }
    public byte Hour { get; set; }
}

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityDbContext<AppUser>(options)
{
    public DbSet<Profile> Profiles => Set<Profile>();
    public DbSet<ProfileLine> ProfileLines => Set<ProfileLine>();
    public DbSet<ProfileStop> ProfileStops => Set<ProfileStop>();
    public DbSet<Invite> Invites => Set<Invite>();
    public DbSet<InviteRedemption> InviteRedemptions => Set<InviteRedemption>();
    public DbSet<EtaEvaluation> EtaEvaluations => Set<EtaEvaluation>();
    public DbSet<SegmentObservation> SegmentObservations => Set<SegmentObservation>();

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        // SQLite non conserva il "Kind" delle date: le si rilegge come UTC, così il JSON porta la "Z".
        builder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        builder.Properties<DateTime?>().HaveConversion<UtcDateTimeConverter>();
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<Profile>(e =>
        {
            e.Property(p => p.Name).HasMaxLength(60);
            e.HasOne<AppUser>().WithMany(u => u.Profiles).HasForeignKey(p => p.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(p => p.Lines).WithOne().HasForeignKey(l => l.ProfileId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(p => p.Stops).WithOne().HasForeignKey(s => s.ProfileId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(p => p.UserId);
        });
        builder.Entity<ProfileLine>(e =>
        {
            e.Property(l => l.RouteId).HasMaxLength(64);
            e.HasIndex(l => new { l.ProfileId, l.RouteId }).IsUnique();
            e.HasIndex(l => l.RouteId);
        });
        builder.Entity<ProfileStop>(e =>
        {
            e.Property(s => s.StopId).HasMaxLength(64);
            e.HasIndex(s => new { s.ProfileId, s.StopId }).IsUnique();
        });
        builder.Entity<Invite>(e =>
        {
            e.HasKey(i => i.Code);
            e.Property(i => i.Code).HasMaxLength(32);
            e.Property(i => i.Note).HasMaxLength(100);
            e.Property(i => i.Email).HasMaxLength(256);
            e.Property(i => i.MailingList).HasMaxLength(256);
            e.Property(i => i.EmailError).HasMaxLength(300);
            e.HasMany(i => i.Redemptions).WithOne().HasForeignKey(r => r.InviteCode).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<InviteRedemption>(e =>
        {
            e.Property(r => r.InviteCode).HasMaxLength(32);
            e.Property(r => r.Email).HasMaxLength(256);
            e.HasIndex(r => r.InviteCode);
        });
        builder.Entity<SegmentObservation>(e =>
        {
            e.Property(o => o.FromStopId).HasMaxLength(64);
            e.Property(o => o.ToStopId).HasMaxLength(64);
            e.Property(o => o.RouteId).HasMaxLength(64);
            e.HasIndex(o => new { o.FromStopId, o.ToStopId, o.DayType, o.Hour, o.DepartedAt });
            e.HasIndex(o => o.DepartedAt);
        });
        builder.Entity<EtaEvaluation>(e =>
        {
            e.Property(o => o.RouteId).HasMaxLength(64);
            e.Property(o => o.StopId).HasMaxLength(64);
            e.HasIndex(o => o.PredictedAt);
        });
    }
}

public sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
    v => v.Kind == DateTimeKind.Utc ? v : v.ToUniversalTime(),
    v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

/// <summary>Usato solo da "dotnet ef" per generare le migrazioni.</summary>
public sealed class DesignTimeFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=design.db").Options);
}
