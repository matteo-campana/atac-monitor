// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Security.Claims;
using System.Security.Cryptography;
using AtacMonitor.Data;
using AtacMonitor.Mail;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AtacMonitor.Api;

public sealed record LoginRequest(string Email, string Password, bool Remember = true);

public sealed record RegisterRequest(string? Email, string Password, string InviteCode);

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public sealed record MeResponse(string Email, bool IsAdmin);

public sealed record ForgotPasswordRequest(string? Email);

public sealed record ResetPasswordRequest(string? UserId, string? Token, string Password);

/// <summary>Aggiunge al cookie di login l'informazione "è amministratore".</summary>
public sealed class AppClaimsFactory(UserManager<AppUser> users, IOptions<IdentityOptions> options)
    : UserClaimsPrincipalFactory<AppUser>(users, options)
{
    public const string AdminClaim = "atac_admin";

    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(AppUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        if (user.IsAdmin) identity.AddClaim(new Claim(AdminClaim, "true"));
        return identity;
    }
}

public static class AuthEndpoints
{
    public const string RateLimitPolicy = "auth";

    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth").RequireRateLimiting(RateLimitPolicy);

        group.MapPost("/login", async (LoginRequest req, UserManager<AppUser> users, SignInManager<AppUser> signIn) =>
        {
            var user = await users.FindByEmailAsync(req.Email.Trim());
            if (user is null) return ProfileEndpoints.Problem("Email o password non corretti.", 401);
            var result = await signIn.PasswordSignInAsync(user, req.Password, req.Remember, lockoutOnFailure: true);
            if (result.IsLockedOut) return ProfileEndpoints.Problem("Troppi tentativi falliti: riprova tra 15 minuti.", 429);
            if (!result.Succeeded) return ProfileEndpoints.Problem("Email o password non corretti.", 401);
            return Results.Ok(new MeResponse(user.Email!, user.IsAdmin));
        });

        // Dati dell'invito per la pagina di registrazione: se è personale, l'email da usare.
        group.MapGet("/invite/{code}", async (string code, AppDbContext db) =>
        {
            var invite = await db.Invites.AsNoTracking().FirstOrDefaultAsync(i => i.Code == NormalizeCode(code));
            if (InviteRules.CheckRedeem(invite, email: null, DateTime.UtcNow) is { } error) return ProfileEndpoints.Problem(error);
            return Results.Ok(new { invite!.Email, invite.ExpiresAt, Personal = invite.MaxUses == 1 });
        });

        group.MapPost("/register", async (RegisterRequest req, UserManager<AppUser> users, SignInManager<AppUser> signIn, AppDbContext db) =>
        {
            var code = NormalizeCode(req.InviteCode);
            var email = (req.Email ?? string.Empty).Trim();
            var now = DateTime.UtcNow;
            var invite = await db.Invites.AsNoTracking().FirstOrDefaultAsync(i => i.Code == code);
            if (InviteRules.CheckRedeem(invite, email, now) is { } error) return ProfileEndpoints.Problem(error);

            // Tutto in una transazione: se la creazione dell'account fallisce, il posto torna libero.
            await using var transaction = await db.Database.BeginTransactionAsync();
            // Prenota un posto in modo atomico: due registrazioni contemporanee non superano il limite.
            var reserved = await db.Invites
                .Where(i => i.Code == code && i.RevokedAt == null && i.ExpiresAt >= now && i.UseCount < i.MaxUses)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.UseCount, i => i.UseCount + 1));
            if (reserved == 0) return ProfileEndpoints.Problem(InviteRules.CheckRedeem(invite, email, now) ?? "Questo link ha raggiunto il numero massimo di iscrizioni.");

            var user = new AppUser { UserName = email, Email = email, EmailConfirmed = true };
            var created = await users.CreateAsync(user, req.Password);
            if (!created.Succeeded) return ProfileEndpoints.Problem(Describe(created));

            db.InviteRedemptions.Add(new InviteRedemption { InviteCode = code, UserId = user.Id, Email = email, RedeemedAt = now });
            db.Profiles.Add(new Profile { UserId = user.Id, Name = "Il mio profilo" });
            await db.SaveChangesAsync();
            await transaction.CommitAsync();

            await signIn.SignInAsync(user, isPersistent: true);
            return Results.Ok(new MeResponse(user.Email!, user.IsAdmin));
        });

        // "Password dimenticata": risponde sempre allo stesso modo, così non rivela quali email hanno un account.
        // L'email parte in background: anche il tempo di risposta non dice se l'account esiste.
        group.MapPost("/forgot-password", async (ForgotPasswordRequest req, UserManager<AppUser> users, MailgunClient mail,
            PasswordResetThrottle throttle, IOptions<AppOptions> options, ILoggerFactory logs) =>
        {
            if (PasswordResetBaseUrl(options.Value, mail) is not { } baseUrl)
                return ProfileEndpoints.Problem("Recupero della password non disponibile: chiedi a un amministratore di reimpostarla.", 404);
            var email = req.Email?.Trim();
            var user = string.IsNullOrEmpty(email) || email.Length > 256 ? null : await users.FindByEmailAsync(email);
            if (user?.Email is not null && throttle.TryAcquire(user.Id, DateTimeOffset.UtcNow))
            {
                var message = await BuildResetEmailAsync(user, users, baseUrl);
                var logger = logs.CreateLogger("PasswordReset");
                _ = Task.Run(async () =>
                {
                    try { await mail.SendAsync(message, CancellationToken.None); }
                    catch (MailException ex) { logger.LogWarning("Email di reset della password non inviata: {Error}", ex.Message); }
                });
            }
            return Results.Ok(new { Sent = true });
        });

        group.MapPost("/reset-password", async (ResetPasswordRequest req, UserManager<AppUser> users, SignInManager<AppUser> signIn) =>
        {
            const string InvalidLink = "Il link non è valido o è scaduto: chiedine uno nuovo da \"Password dimenticata?\".";
            var token = PasswordResetEmail.DecodeToken(req.Token);
            var user = token is null || string.IsNullOrWhiteSpace(req.UserId) ? null : await users.FindByIdAsync(req.UserId);
            if (user is null) return ProfileEndpoints.Problem(InvalidLink);
            // Cambia anche il security stamp: il token non vale più e le altre sessioni si chiudono entro un minuto.
            var result = await users.ResetPasswordAsync(user, token!, req.Password);
            if (!result.Succeeded)
                return ProfileEndpoints.Problem(result.Errors.Any(e => e.Code == "InvalidToken") ? InvalidLink : Describe(result));
            // Chi ha appena dimostrato di leggere la propria email non resta bloccato dai tentativi falliti.
            await users.SetLockoutEndDateAsync(user, null);
            await users.ResetAccessFailedCountAsync(user);
            await signIn.SignInAsync(user, isPersistent: true);
            return Results.Ok(new MeResponse(user.Email!, user.IsAdmin));
        });

        group.MapPost("/logout", async (SignInManager<AppUser> signIn) =>
        {
            await signIn.SignOutAsync();
            return Results.NoContent();
        });

        group.MapGet("/me", async (ClaimsPrincipal principal, UserManager<AppUser> users) =>
        {
            var user = await users.GetUserAsync(principal);
            return user is null ? Results.Unauthorized() : Results.Ok(new MeResponse(user.Email!, user.IsAdmin));
        }).RequireAuthorization();

        group.MapPost("/password", async (ChangePasswordRequest req, ClaimsPrincipal principal, UserManager<AppUser> users, SignInManager<AppUser> signIn) =>
        {
            var user = await users.GetUserAsync(principal);
            if (user is null) return Results.Unauthorized();
            var result = await users.ChangePasswordAsync(user, req.CurrentPassword, req.NewPassword);
            if (!result.Succeeded) return ProfileEndpoints.Problem(Describe(result));
            await signIn.RefreshSignInAsync(user);
            return Results.NoContent();
        }).RequireAuthorization();
    }

    /// <summary>
    /// Indirizzo per i link di reset, oppure null se la funzione è spenta. Serve PUBLIC_URL: l'indirizzo della
    /// richiesta non basta, perché chiunque può falsificare Host o X-Forwarded-Host e farsi mandare nell'email
    /// di un altro un link al proprio sito (e così rubargli il token).
    /// </summary>
    public static string? PasswordResetBaseUrl(AppOptions options, MailgunClient mail) =>
        mail.Settings is null ? null : options.PublicBaseUrl;

    /// <summary>Email con un nuovo token di reset per l'utente.</summary>
    public static async Task<EmailMessage> BuildResetEmailAsync(AppUser user, UserManager<AppUser> users, string baseUrl)
    {
        var token = await users.GeneratePasswordResetTokenAsync(user);
        var link = PasswordResetEmail.Link(baseUrl, user.Id, token);
        return PasswordResetEmail.Build(user.Email!, baseUrl, link, DateTime.UtcNow.Add(PasswordResetEmail.Lifespan));
    }

    public static string NewInviteCode()
    {
        const string alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789"; // senza caratteri ambigui (0/O, 1/I/L)
        var chars = RandomNumberGenerator.GetItems<char>(alphabet, 10);
        return new string(chars, 0, 5) + "-" + new string(chars, 5, 5);
    }

    public static string NormalizeCode(string code)
    {
        var clean = new string((code ?? string.Empty).ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
        return clean.Length == 10 ? clean[..5] + "-" + clean[5..] : clean;
    }

    /// <summary>Traduce gli errori di Identity in italiano.</summary>
    public static string Describe(IdentityResult result) => string.Join(" ", result.Errors.Select(e => e.Code switch
    {
        "DuplicateUserName" or "DuplicateEmail" => "Esiste già un account con questa email.",
        "InvalidEmail" or "InvalidUserName" => "Email non valida.",
        "PasswordTooShort" => "La password deve avere almeno 8 caratteri.",
        "PasswordMismatch" => "La password attuale non è corretta.",
        "InvalidToken" => "Il link non è valido o è scaduto.",
        "PasswordRequiresUniqueChars" => "La password deve contenere caratteri diversi tra loro.",
        _ => e.Description,
    }).Distinct());
}
