// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Text;
using AtacMonitor.Api;
using AtacMonitor.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AtacMonitor;

/// <summary>
/// <c>dotnet AtacMonitor.dll reset-admin [email] [password]</c>: crea l'amministratore o ne reimposta la password.
/// Senza argomenti usa ADMIN_EMAIL e ADMIN_PASSWORD; con la sola email chiede la password senza mostrarla.
/// </summary>
public static class AdminCli
{
    public static async Task<int> ResetAdminAsync(IServiceProvider services, string[] args)
    {
        await using var scope = services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var options = sp.GetRequiredService<IOptions<AppOptions>>().Value;
        var db = sp.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync();

        var email = (args.Length > 0 ? args[0] : options.AdminEmail)?.Trim();
        if (string.IsNullOrEmpty(email))
        {
            Console.Error.WriteLine("Indica l'email: reset-admin tu@example.com");
            return 2;
        }

        var password = args.Length > 1 ? args[1] : args.Length == 1 ? ReadPassword() : options.AdminPassword;
        if (string.IsNullOrEmpty(password))
        {
            Console.Error.WriteLine("Password mancante.");
            return 2;
        }

        var users = sp.GetRequiredService<UserManager<AppUser>>();
        var user = await users.FindByEmailAsync(email);
        IdentityResult result;
        if (user is null)
        {
            user = new AppUser { UserName = email, Email = email, EmailConfirmed = true, IsAdmin = true };
            result = await users.CreateAsync(user, password);
            if (result.Succeeded)
            {
                db.Profiles.Add(new Profile { UserId = user.Id, Name = "Il mio profilo" });
                await db.SaveChangesAsync();
            }
        }
        else
        {
            user.IsAdmin = true;
            await users.UpdateAsync(user);
            var token = await users.GeneratePasswordResetTokenAsync(user);
            result = await users.ResetPasswordAsync(user, token, password);
            await users.SetLockoutEndDateAsync(user, null); // sblocca dopo troppi tentativi falliti
            await users.ResetAccessFailedCountAsync(user);
        }

        if (!result.Succeeded)
        {
            Console.Error.WriteLine($"Operazione fallita: {AuthEndpoints.Describe(result)}");
            return 1;
        }
        Console.WriteLine($"Amministratore {email} pronto: password di {password.Length} caratteri impostata. Ora puoi accedere.");
        return 0;
    }

    private static string ReadPassword()
    {
        Console.Write("Nuova password (almeno 8 caratteri): ");
        if (Console.IsInputRedirected) return Console.ReadLine() ?? string.Empty;
        var sb = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter) break;
            if (key.Key == ConsoleKey.Backspace) { if (sb.Length > 0) sb.Length--; continue; }
            if (!char.IsControl(key.KeyChar)) sb.Append(key.KeyChar);
        }
        Console.WriteLine();
        return sb.ToString();
    }
}
