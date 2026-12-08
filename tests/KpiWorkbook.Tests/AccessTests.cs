using System.Security.Claims;
using KpiWorkbook.Api;
using KpiWorkbook.Api.Auth;
using KpiWorkbook.Api.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace KpiWorkbook.Tests;

/// <summary>Who may see and change what: group and hospital users, roles admin / editor / viewer.</summary>
public sealed class AccessTests
{
    private static Access User(string role, string? hospital, string name = "u1")
    {
        var claims = new List<Claim> { new(ClaimTypes.Name, name), new(ClaimTypes.Role, role) };
        if (hospital is not null) claims.Add(new Claim(Roles.HospitalClaim, hospital));
        return Access.Of(new ClaimsPrincipal(new ClaimsIdentity(claims, "test")));
    }

    private static void Denied(Action a) => Assert.Equal(403, Assert.Throws<AppError>(a).Status);

    [Fact]
    public void Group_users_read_every_hospital_and_the_group()
    {
        foreach (var role in new[] { Roles.Admin, Roles.Viewer })
        {
            var a = User(role, null);
            Assert.Equal("al-rayan", a.Read("al-rayan"));
            Assert.Null(a.Read(null));
            a.CheckRead("al-sahafa");
            a.CheckGroup();
        }
    }

    [Fact]
    public void Hospital_users_read_their_own_hospital_only()
    {
        foreach (var role in new[] { Roles.Admin, Roles.Editor, Roles.Viewer })
        {
            var a = User(role, "al-rayan");
            Assert.Equal("al-rayan", a.Read(null));        // no hospital asked: their own
            Assert.Equal("al-rayan", a.Read("al-rayan"));
            Denied(() => a.Read("al-suwaidi"));
            Denied(() => a.CheckRead("al-suwaidi"));
            Denied(() => a.CheckGroup());
        }
    }

    [Fact]
    public void Adding_weeks_needs_admin_or_editor()
    {
        Assert.Equal("al-rayan", User(Roles.Admin, null).AddWeek("al-rayan"));
        Assert.Equal("al-rayan", User(Roles.Admin, "al-rayan").AddWeek(null));
        Assert.Equal("al-rayan", User(Roles.Editor, "al-rayan").AddWeek("al-rayan"));
        Denied(() => User(Roles.Editor, "al-rayan").AddWeek("al-sahafa"));
        Denied(() => User(Roles.Viewer, null).AddWeek("al-rayan"));
        Denied(() => User(Roles.Viewer, "al-rayan").AddWeek(null));
    }

    [Fact]
    public void Editors_change_only_the_weeks_they_added()
    {
        var editor = User(Roles.Editor, "al-rayan", "sara");
        editor.CheckEditWeek("al-rayan", "sara");
        editor.CheckEditWeek("al-rayan", "SARA");
        Denied(() => editor.CheckEditWeek("al-rayan", "omar"));
        Denied(() => editor.CheckEditWeek("al-sahafa", "sara"));
        Denied(() => editor.CheckDeleteWeek("al-rayan"));

        var admin = User(Roles.Admin, "al-rayan");
        admin.CheckEditWeek("al-rayan", "omar");
        admin.CheckDeleteWeek("al-rayan");
        Denied(() => admin.CheckEditWeek("al-sahafa", "omar"));
        Denied(() => admin.CheckDeleteWeek("al-sahafa"));

        User(Roles.Admin, null).CheckDeleteWeek("al-sahafa");
        Denied(() => User(Roles.Viewer, null).CheckEditWeek("al-rayan", "u1"));
        Denied(() => User(Roles.Viewer, "al-rayan", "omar").CheckEditWeek("al-rayan", "omar"));
    }

    [Fact]
    public void Settings_group_admin_everything_hospital_admin_their_own()
    {
        User(Roles.Admin, null).CheckHospitalSettings(null);
        User(Roles.Admin, null).CheckHospitalSettings("al-sahafa");
        User(Roles.Admin, "al-rayan").CheckHospitalSettings("al-rayan");
        Denied(() => User(Roles.Admin, "al-rayan").CheckHospitalSettings(null));          // the group's targets
        Denied(() => User(Roles.Admin, "al-rayan").CheckHospitalSettings("al-sahafa"));
        Denied(() => User(Roles.Editor, "al-rayan").CheckHospitalSettings("al-rayan"));
        Denied(() => User(Roles.Viewer, null).CheckHospitalSettings("al-rayan"));
    }

    private static async Task<(SqliteConnection, KpiDbContext, UserService)> Users()
    {
        var conn = new SqliteConnection("Data Source=:memory:");
        await conn.OpenAsync();
        var db = new KpiDbContext(new DbContextOptionsBuilder<KpiDbContext>().UseSqlite(conn).Options);
        await db.Database.EnsureCreatedAsync();
        await SchemaUpgrade.RunAsync(db);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Auth:MinPasswordLength"] = "4" }).Build();
        var users = new UserService(db, config);
        await users.SeedAsync(default);
        await users.SetupAsync(new() { ["admin"] = "pass1" }, default);
        return (conn, db, users);
    }

    [Fact]
    public async Task Users_get_a_hospital_and_a_role_that_fits_it()
    {
        var (conn, db, users) = await Users();
        await using var _ = conn; await using var __ = db;

        var sara = await users.AddAsync(new UserEdit("sara", "Sara", Roles.Editor, "al-rayan", "pass1"), default);
        Assert.Equal(("al-rayan", Roles.Editor), (sara.Hospital, sara.Role));
        var viewer = await users.AddAsync(new UserEdit("gv", "Group viewer", Roles.Viewer, null, "pass1"), default);
        Assert.Null(viewer.Hospital);

        // Editor is for hospital users only; the hospital must exist; old role names are refused.
        Assert.Equal(400, (await Assert.ThrowsAsync<AppError>(() => users.AddAsync(new UserEdit("x1", "X", Roles.Editor, null, "pass1"), default))).Status);
        await Assert.ThrowsAsync<AppError>(() => users.AddAsync(new UserEdit("x2", "X", Roles.Viewer, "nowhere", "pass1"), default));
        await Assert.ThrowsAsync<AppError>(() => users.AddAsync(new UserEdit("x3", "X", "office", null, "pass1"), default));

        // Moving a user to another hospital ends their sessions (the stamp changes).
        var before = UserService.Stamp(await db.Users.AsNoTracking().FirstAsync(u => u.Id == sara.Id));
        var admin = (await users.ListAsync(default)).First(u => u.UserName == "admin");
        await users.UpdateAsync(sara.Id, admin.Id, new UserEdit("sara", "Sara", Roles.Editor, "al-sahafa", null), default);
        Assert.NotEqual(before, UserService.Stamp(await db.Users.AsNoTracking().FirstAsync(u => u.Id == sara.Id)));
    }

    [Fact]
    public async Task A_group_admin_always_remains()
    {
        var (conn, db, users) = await Users();
        await using var _ = conn; await using var __ = db;
        var admin = (await users.ListAsync(default)).Single();
        var other = await users.AddAsync(new UserEdit("ra", "Rayan admin", Roles.Admin, "al-rayan", "pass1"), default);

        // You cannot make yourself a hospital user or a viewer.
        await Assert.ThrowsAsync<AppError>(() => users.UpdateAsync(admin.Id, admin.Id, new UserEdit("admin", "A", Roles.Admin, "al-rayan", null), default));
        await Assert.ThrowsAsync<AppError>(() => users.UpdateAsync(admin.Id, admin.Id, new UserEdit("admin", "A", Roles.Viewer, null, null), default));
        // A hospital admin does not count as the remaining group admin.
        await Assert.ThrowsAsync<AppError>(() => users.UpdateAsync(admin.Id, other.Id, new UserEdit("admin", "A", Roles.Admin, "al-rayan", null), default));
        await Assert.ThrowsAsync<AppError>(() => users.DeleteAsync(admin.Id, other.Id, default));
    }

    [Fact]
    public async Task Renaming_a_user_keeps_their_weeks_theirs()
    {
        var (conn, db, users) = await Users();
        await using var _ = conn; await using var __ = db;
        var admin = (await users.ListAsync(default)).Single();
        var sara = await users.AddAsync(new UserEdit("sara", "Sara", Roles.Editor, "al-rayan", "pass1"), default);
        var rayan = await db.Hospitals.FirstAsync(h => h.Slug == "al-rayan");
        db.KpiWeeks.Add(new KpiWeek { Id = Guid.NewGuid(), HospitalId = rayan.Id, Title = "W", CreatedBy = "sara", UpdatedBy = "sara" });
        await db.SaveChangesAsync();

        await users.UpdateAsync(sara.Id, admin.Id, new UserEdit("sara.k", "Sara", Roles.Editor, "al-rayan", null), default);
        Assert.Equal("sara.k", (await db.KpiWeeks.AsNoTracking().SingleAsync()).CreatedBy);
    }

    [Fact]
    public async Task Upgrade_turns_office_users_into_group_viewers()
    {
        await using var conn = new SqliteConnection("Data Source=:memory:");
        await conn.OpenAsync();
        await using var db = new KpiDbContext(new DbContextOptionsBuilder<KpiDbContext>().UseSqlite(conn).Options);
        await db.Database.EnsureCreatedAsync();
        db.Users.Add(new AppUser { Id = Guid.NewGuid(), UserName = "office", DisplayName = "Office", Role = "office" });
        await db.SaveChangesAsync();
        await SchemaUpgrade.RunAsync(db);
        var u = await db.Users.AsNoTracking().SingleAsync();
        Assert.Equal((Roles.Viewer, (Guid?)null), (u.Role, u.HospitalId));
    }
}
