using KpiWorkbook.Api.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace KpiWorkbook.Api.Auth;

/// <summary>
/// Roles. A user is of the group (every hospital) or of one hospital, and has one role there:
/// admin: everything in their scope · editor (hospital users only): adds weeks and changes the weeks they added · viewer: reads only.
/// </summary>
public static class Roles
{
    public const string Admin = "admin", Editor = "editor", Viewer = "viewer";
    /// <summary>Policy: an admin of the group (users, clinics, rejection mapping, group targets, settings import).</summary>
    public const string GroupAdmin = "group-admin";
    /// <summary>The claim holding the user's hospital slug; absent for group users.</summary>
    public const string HospitalClaim = "hospital";
}

/// <summary>A user. Hospital: the slug of the user's hospital; null = the group.</summary>
public sealed record UserDto(Guid Id, string UserName, string DisplayName, string Role, string? Hospital, bool HasPassword, DateTime? LastSignInAt, DateTime? LockedUntil);
/// <summary>Add or edit a user. Hospital: a slug, or null / blank for the group. On edit a blank password keeps the current one.</summary>
public sealed record UserEdit(string? UserName, string? DisplayName, string? Role, string? Hospital, string? Password);

/// <summary>
/// The app's users, each of the group or of one hospital, with a role (see <see cref="Roles"/>).
/// The first start creates "admin" (a group admin) without a password: the setup page sets it (at least
/// Auth:MinPasswordLength characters). After that a group admin adds, edits and deletes users in Settings › Users. 5 wrong passwords lock the user for 15 minutes.
/// </summary>
public sealed class UserService(KpiDbContext db, IConfiguration config)
{
    public const int MaxFailures = 5;
    /// <summary>Shortest password allowed: Auth:MinPasswordLength, 10 unless configured (a local test setup may lower it).</summary>
    public int MinLength => Math.Max(1, config.GetValue("Auth:MinPasswordLength", 10));
    public static readonly TimeSpan Lockout = TimeSpan.FromMinutes(15);
    private static readonly PasswordHasher<AppUser> Hasher = new();

    /// <summary>First start (no user at all): create admin, a group admin without a password.</summary>
    public async Task SeedAsync(CancellationToken ct)
    {
        if (await db.Users.AnyAsync(ct)) return;
        db.Users.Add(new AppUser { Id = Guid.NewGuid(), UserName = "admin", DisplayName = "Administrator", Role = Roles.Admin });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>The slug of the user's hospital (for the sign-in claim); null = the group.</summary>
    public async Task<string?> HospitalSlugAsync(AppUser u, CancellationToken ct) =>
        u.HospitalId is { } id ? await db.Hospitals.Where(h => h.Id == id).Select(h => h.Slug).FirstOrDefaultAsync(ct) : null;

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

    public async Task<List<UserDto>> ListAsync(CancellationToken ct)
    {
        var slugs = await db.Hospitals.AsNoTracking().ToDictionaryAsync(h => h.Id, h => h.Slug, ct);
        return (await db.Users.AsNoTracking().OrderBy(u => u.UserName).ToListAsync(ct))
            .Select(u => new UserDto(u.Id, u.UserName, u.DisplayName, u.Role, u.HospitalId is { } h ? slugs.GetValueOrDefault(h) : null,
                u.PasswordHash is not null, u.LastSignInAt, u.LockedUntil)).ToList();
    }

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
        if (id == me && (e.Role != Roles.Admin || !string.IsNullOrWhiteSpace(e.Hospital)))
            throw AppError.Invalid("You cannot take group admin access from yourself: ask another group admin.");
        var oldName = u.UserName;
        await ApplyAsync(u, e, isNew: false, ct);
        // The weeks a user added stay theirs (an editor may change only those) when the user name changes.
        if (u.UserName != oldName) await db.KpiWeeks.Where(w => w.CreatedBy == oldName).ExecuteUpdateAsync(x => x.SetProperty(w => w.CreatedBy, u.UserName), ct);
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
        Guid? hospitalId = null;
        if (!string.IsNullOrWhiteSpace(e.Hospital))
            hospitalId = (await db.Hospitals.FirstOrDefaultAsync(h => h.Slug == e.Hospital.Trim(), ct) ?? throw AppError.Invalid($"There is no hospital \"{e.Hospital}\".")).Id;
        if (hospitalId is null && e.Role is not (Roles.Admin or Roles.Viewer)) throw AppError.Invalid("Choose the role of a group user: admin or viewer.");
        if (hospitalId is not null && e.Role is not (Roles.Admin or Roles.Editor or Roles.Viewer)) throw AppError.Invalid("Choose the role: admin, editor or viewer.");
        if (isNew || !string.IsNullOrEmpty(e.Password))
        {
            Check(e.Password, name);
            u.PasswordHash = Hasher.HashPassword(u, e.Password!);
            u.FailedAttempts = 0; u.LockedUntil = null;
        }
        u.UserName = name; u.DisplayName = full; u.Role = e.Role; u.HospitalId = hospitalId;
    }

    /// <summary>At least one group admin with a password must remain, or no one could manage users and settings.</summary>
    private async Task EnsureAnAdminAsync(AppUser? changed, CancellationToken ct)
    {
        var admins = await db.Users.Where(x => x.Role == Roles.Admin && x.HospitalId == null && x.PasswordHash != null).Select(x => x.Id).ToListAsync(ct);
        var removed = db.ChangeTracker.Entries<AppUser>().Where(x => x.State == EntityState.Deleted).Select(x => x.Entity.Id).ToHashSet();
        var count = admins.Count(id => !removed.Contains(id) && id != changed?.Id) + (changed is { Role: Roles.Admin, HospitalId: null, PasswordHash: not null } ? 1 : 0);
        if (count == 0) throw AppError.Invalid("Keep at least one group admin.");
    }

    /// <summary>Command line --reset-admin: clear the password of "admin" (made a group admin), or of the first group admin, so the setup page asks for a new one.</summary>
    public async Task<string> ResetAdminAsync(CancellationToken ct)
    {
        var u = await db.Users.FirstOrDefaultAsync(x => x.UserName == "admin", ct)
            ?? await db.Users.Where(x => x.Role == Roles.Admin && x.HospitalId == null).OrderBy(x => x.UserName).FirstOrDefaultAsync(ct);
        if (u is null)
        {
            db.Users.Add(u = new AppUser { Id = Guid.NewGuid(), UserName = "admin", DisplayName = "Administrator", Role = Roles.Admin });
        }
        u.Role = Roles.Admin; u.HospitalId = null;
        u.PasswordHash = null; u.FailedAttempts = 0; u.LockedUntil = null;
        await db.SaveChangesAsync(ct);
        return u.UserName;
    }

    /// <summary>A stamp of the user's password, name, role and hospital: a session from before any of them changed stops working.</summary>
    public static string Stamp(AppUser u) => u.PasswordHash is null ? ""
        : Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes($"{u.PasswordHash}|{u.UserName}|{u.Role}|{u.HospitalId}")))[..16];

    private void Check(string? pw, string user)
    {
        if (string.IsNullOrEmpty(pw) || pw.Length < MinLength) throw AppError.Invalid($"The password for {user} needs at least {MinLength} characters.");
        if (pw.Length > 200) throw AppError.Invalid("The password is too long.");
    }
}
