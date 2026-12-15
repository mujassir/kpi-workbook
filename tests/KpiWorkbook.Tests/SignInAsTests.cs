using System.Security.Claims;
using KpiWorkbook.Api.Api;
using KpiWorkbook.Api.Auth;
using KpiWorkbook.Api.Data;

namespace KpiWorkbook.Tests;

/// <summary>A "sign in as" session lasts only while the group admin behind it is unchanged.</summary>
public sealed class SignInAsTests
{
    private static AppUser Admin() => new() { Id = Guid.NewGuid(), UserName = "admin", DisplayName = "Administrator", Role = Roles.Admin, PasswordHash = "hash" };

    private static ClaimsPrincipal SessionBy(AppUser actor) =>
        new(new ClaimsIdentity([new Claim(Endpoints.ActorClaim, actor.Id.ToString()), new Claim(Endpoints.ActorStampClaim, UserService.Stamp(actor))], "test"));

    [Fact]
    public void The_admin_behind_the_session_must_still_be_an_unchanged_group_admin()
    {
        var admin = Admin();
        var session = SessionBy(admin);
        Assert.True(Endpoints.ActorStillValid(admin, session));
        Assert.False(Endpoints.ActorStillValid(null, session));                                              // deleted
        Assert.False(Endpoints.ActorStillValid(Clone(admin, a => a.Role = Roles.Editor), session));          // no longer an admin
        Assert.False(Endpoints.ActorStillValid(Clone(admin, a => a.HospitalId = Guid.NewGuid()), session));  // now a hospital admin
        Assert.False(Endpoints.ActorStillValid(Clone(admin, a => a.PasswordHash = "new"), session));         // password changed
    }

    [Fact]
    public void The_session_lasts_thirty_minutes_from_when_it_began()
    {
        var begun = new DateTime(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc);
        var session = new ClaimsPrincipal(new ClaimsIdentity([new Claim(Endpoints.ActorSinceClaim, begun.ToString("O"))], "test"));
        Assert.True(Endpoints.ActorWithinLimit(session, begun.AddMinutes(29)));
        Assert.False(Endpoints.ActorWithinLimit(session, begun.AddMinutes(31)));
        Assert.False(Endpoints.ActorWithinLimit(session, begun.AddMinutes(-1)));                                   // a clock that went back
        Assert.False(Endpoints.ActorWithinLimit(new ClaimsPrincipal(new ClaimsIdentity([], "test")), begun));      // no start: not trusted
    }

    private static AppUser Clone(AppUser a, Action<AppUser> change)
    {
        var c = new AppUser { Id = a.Id, UserName = a.UserName, DisplayName = a.DisplayName, Role = a.Role, HospitalId = a.HospitalId, PasswordHash = a.PasswordHash };
        change(c);
        return c;
    }
}
