using KpiWorkbook.Api.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace KpiWorkbook.Api.Auth;

public static class Roles
{
    public const string Admin = "admin", Office = "office";
}

public sealed record UserDto(Guid Id, string UserName, string DisplayName, string Role, bool HasPassword, DateTime? LastSignInAt, DateTime? LockedUntil);
/// <summary>Add or edit a user. On edit a blank password keeps the current one.</summary>
public sealed record UserEdit(string? UserName, string? DisplayName, string? Role, string? Password);

/// <summary>
/// The app's users. Role admin: everything; role office: dashboards and week data (no delete, no settings).
/// The first start creates "admin" and "office" without passwords: the setup page sets them (at least
/// Auth:MinPasswordLength characters). After that an admin adds, edits and deletes users in Settings › Users. 5 wrong passwords lock the user for 15 minutes.
/// </summary>
public sealed class UserService(KpiDbContext db, IConfiguration config)
{
    public const int MaxFailures = 5;
    /// <summary>Shortest password allowed: Auth:MinPasswordLength, 10 unless configured (a local test setup may lower it).</summary>
    public int MinLength => Math.Max(1, config.GetValue("Auth:MinPasswordLength", 10));
    public static readonly TimeSpan Lockout = TimeSpan.FromMinutes(15);
    private static readonly PasswordHasher<AppUser> Hasher = new();

    /// <summary>First start (no user at all): create admin and office, without passwords.</summary>
    public async Task SeedAsync(CancellationToken ct)
    {
        if (await db.Users.AnyAsync(ct)) return;
        db.Users.Add(new AppUser { Id = Guid.NewGuid(), UserName = "admin", DisplayName = "Administrator", Role = Roles.Admin });
        db.Users.Add(new AppUser { Id = Guid.NewGuid(), UserName = "office", DisplayName = "Office user", Role = Roles.Office });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Users that still need a password (setup is open only while this is not empty).</summary>
    public async Task<List<string>> MissingPasswordsAsync(CancellationToken ct) =>
        await db.Users.Where(u => u.PasswordHash == null).OrderBy(u => u.UserName).Select(u => u.UserName).ToListAsync(ct);

    /// <summary>Set passwords for the users that have none (first start, or after --reset-admin).</summary>
    public async Task SetupAsync(Dictionary<string, string> passwords, CancellationToken ct)
    {
        var missing = await db.Users.Where(u => u.PasswordHash == null).ToListAsync(ct);
        if (missing.Count == 0) throw AppError.Forbidden("Setup is already done. Sign in instead.");
        foreach (var u in missing)
        {
            if (!passwords.TryGetValue(u.UserName, out var pw)) throw AppError.Invalid($"Choose a password for {u.UserName}.");
            Check(pw, u.UserName);
            u.PasswordHash = Hasher.HashPassword(u, pw);
            u.FailedAttempts = 0; u.LockedUntil = null;
        }
        await db.SaveChangesAsync(ct);
    }

    public async Task<AppUser> SignInAsync(string userName, string password, CancellationToken ct)
    {
        const string wrong = "Wrong user name or password.";
        var u = await db.Users.FirstOrDefaultAsync(x => x.UserName == (userName ?? "").Trim().ToLower(), ct);
        if (u is null) throw new AppError(401, wrong);
        if (u.PasswordHash is null) throw new AppError(401, "This user has no password yet: finish the setup page first.");
        var now = DateTime.UtcNow;
        if (u.LockedUntil > now) throw new AppError(423, $"Too many wrong passwords. Try again after {u.LockedUntil:HH:mm} UTC.");
        if (Hasher.VerifyHashedPassword(u, u.PasswordHash, password ?? "") == PasswordVerificationResult.Failed)
        {
            u.FailedAttempts++;
            if (u.FailedAttempts >= MaxFailures) { u.LockedUntil = now + Lockout; u.FailedAttempts = 0; }
            await db.SaveChangesAsync(ct);
            throw new AppError(401, wrong);
        }
        u.FailedAttempts = 0; u.LockedUntil = null; u.LastSignInAt = now;
        await db.SaveChangesAsync(ct);
        return u;
    }

    public async Task<List<UserDto>> ListAsync(CancellationToken ct) =>
        (await db.Users.AsNoTracking().OrderBy(u => u.UserName).ToListAsync(ct))
        .Select(u => new UserDto(u.Id, u.UserName, u.DisplayName, u.Role, u.PasswordHash is not null, u.LastSignInAt, u.LockedUntil)).ToList();

    public async Task<UserDto> AddAsync(UserEdit e, CancellationToken ct)
    {
        var u = new AppUser { Id = Guid.NewGuid() };
        await ApplyAsync(u, e, isNew: true, ct);
        db.Users.Add(u);
        await db.SaveChangesAsync(ct);
        return (await ListAsync(ct)).First(x => x.Id == u.Id);
    }

    /// <summary>Change a user. Any change ends that user's open sessions (they sign in again).</summary>
    public async Task<UserDto> UpdateAsync(Guid id, Guid me, UserEdit e, CancellationToken ct)
    {
        var u = await db.Users.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppError.NotFound("The user");
        if (id == me && e.Role is { } r && r != Roles.Admin) throw AppError.Invalid("You cannot take admin access from yourself: ask another admin.");
        await ApplyAsync(u, e, isNew: false, ct);
        await EnsureAnAdminAsync(u, ct);
        await db.SaveChangesAsync(ct);
        return (await ListAsync(ct)).First(x => x.Id == u.Id);
    }

    public async Task DeleteAsync(Guid id, Guid me, CancellationToken ct)
    {
        if (id == me) throw AppError.Invalid("You cannot delete the user you are signed in as.");
        var u = await db.Users.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppError.NotFound("The user");
        db.Users.Remove(u);
        await EnsureAnAdminAsync(null, ct);
        await db.SaveChangesAsync(ct);
    }

    private async Task ApplyAsync(AppUser u, UserEdit e, bool isNew, CancellationToken ct)
    {
        var name = (e.UserName ?? "").Trim().ToLowerInvariant();
        if (!System.Text.RegularExpressions.Regex.IsMatch(name, "^[a-z0-9._-]{2,50}$"))
            throw AppError.Invalid("The user name needs 2–50 characters: letters, digits, dot, dash or underscore, no spaces.");
        if (await db.Users.AnyAsync(x => x.UserName == name && x.Id != u.Id, ct)) throw AppError.Invalid($"There is already a user called {name}.");
        var full = (e.DisplayName ?? "").Trim();
        if (full.Length is 0 or > 100) throw AppError.Invalid("Give the user's full name (at most 100 characters).");
        if (e.Role is not (Roles.Admin or Roles.Office)) throw AppError.Invalid("Choose the access: admin or office.");
        if (isNew || !string.IsNullOrEmpty(e.Password))
        {
            Check(e.Password, name);
            u.PasswordHash = Hasher.HashPassword(u, e.Password!);
            u.FailedAttempts = 0; u.LockedUntil = null;
        }
        u.UserName = name; u.DisplayName = full; u.Role = e.Role;
    }

    /// <summary>At least one admin with a password must remain, or no one could open Settings.</summary>
    private async Task EnsureAnAdminAsync(AppUser? changed, CancellationToken ct)
    {
        var admins = await db.Users.Where(x => x.Role == Roles.Admin && x.PasswordHash != null).Select(x => x.Id).ToListAsync(ct);
        var removed = db.ChangeTracker.Entries<AppUser>().Where(x => x.State == EntityState.Deleted).Select(x => x.Entity.Id).ToHashSet();
        var count = admins.Count(id => !removed.Contains(id) && id != changed?.Id) + (changed is { Role: Roles.Admin, PasswordHash: not null } ? 1 : 0);
        if (count == 0) throw AppError.Invalid("Keep at least one admin user.");
    }

    /// <summary>Command line --reset-admin: clear the password of the first admin user (admin, if it exists) so the setup page asks for a new one.</summary>
    public async Task<string> ResetAdminAsync(CancellationToken ct)
    {
        var u = await db.Users.FirstOrDefaultAsync(x => x.UserName == "admin", ct)
            ?? await db.Users.Where(x => x.Role == Roles.Admin).OrderBy(x => x.UserName).FirstOrDefaultAsync(ct);
        if (u is null)
        {
            db.Users.Add(u = new AppUser { Id = Guid.NewGuid(), UserName = "admin", DisplayName = "Administrator", Role = Roles.Admin });
        }
        u.PasswordHash = null; u.FailedAttempts = 0; u.LockedUntil = null;
        await db.SaveChangesAsync(ct);
        return u.UserName;
    }

    /// <summary>A stamp of the user's password, name and access: a session from before any of them changed stops working.</summary>
    public static string Stamp(AppUser u) => u.PasswordHash is null ? ""
        : Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes($"{u.PasswordHash}|{u.UserName}|{u.Role}")))[..16];

    private void Check(string? pw, string user)
    {
        if (string.IsNullOrEmpty(pw) || pw.Length < MinLength) throw AppError.Invalid($"The password for {user} needs at least {MinLength} characters.");
        if (pw.Length > 200) throw AppError.Invalid("The password is too long.");
    }
}
