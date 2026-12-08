using System.Security.Claims;

namespace KpiWorkbook.Api.Auth;

/// <summary>
/// What the signed-in user may see and change, from their sign-in claims. Every endpoint that reads or changes a
/// hospital's data goes through here, so a hospital user cannot reach another hospital by changing a URL.
/// <list type="bullet">
/// <item>Group admin: everything.</item>
/// <item>Group viewer: every hospital and the group overview; changes nothing.</item>
/// <item>Hospital admin: their hospital's weeks, and its own settings (OR sessions, roster, target overrides).</item>
/// <item>Hospital editor: adds weeks to their hospital and changes the weeks they added.</item>
/// <item>Hospital viewer: their hospital; changes nothing.</item>
/// </list>
/// </summary>
public sealed record Access(string UserName, string Role, string? Hospital)
{
    public static Access Of(ClaimsPrincipal u)
    {
        var h = u.FindFirstValue(Roles.HospitalClaim);
        return new(u.Identity?.Name ?? "", u.FindFirstValue(ClaimTypes.Role) ?? "", string.IsNullOrWhiteSpace(h) ? null : h);
    }

    public bool IsGroup => Hospital is null;
    public bool IsAdmin => Role == Roles.Admin;
    public bool IsGroupAdmin => IsGroup && IsAdmin;

    private const string OwnOnly = "You have access to your own hospital only.";

    /// <summary>The hospital to read: a hospital user always gets their own (asking for another is refused); a group user gets what they asked for.</summary>
    public string? Read(string? asked)
    {
        if (IsGroup) return string.IsNullOrWhiteSpace(asked) ? null : asked;
        if (!string.IsNullOrWhiteSpace(asked) && !string.Equals(asked.Trim(), Hospital, StringComparison.OrdinalIgnoreCase)) throw AppError.Forbidden(OwnOnly);
        return Hospital;
    }

    /// <summary>May this user read this hospital's data?</summary>
    public void CheckRead(string hospital)
    {
        if (!IsGroup && !string.Equals(hospital, Hospital, StringComparison.OrdinalIgnoreCase)) throw AppError.Forbidden(OwnOnly);
    }

    /// <summary>The group overview shows every hospital: group users only.</summary>
    public void CheckGroup()
    {
        if (!IsGroup) throw AppError.Forbidden("The group overview is for group users.");
    }

    /// <summary>Add a week to this hospital (admin, or a hospital's editor), and the hospital it goes to.</summary>
    public string? AddWeek(string? hospital)
    {
        var h = Read(hospital);
        if (!(IsAdmin || Role == Roles.Editor)) throw AppError.Forbidden("Viewers cannot add weeks.");
        return h;
    }

    /// <summary>Change a week: an admin of its hospital (or of the group), or the editor who added it.</summary>
    public void CheckEditWeek(string hospital, string createdBy)
    {
        CheckRead(hospital);
        if (IsAdmin) return;
        if (Role == Roles.Editor && string.Equals(createdBy, UserName, StringComparison.OrdinalIgnoreCase)) return;
        throw AppError.Forbidden(Role == Roles.Editor ? $"You can change only the weeks you added. This week was added by {createdBy}." : "Viewers cannot change weeks.");
    }

    /// <summary>Delete a week: admins only.</summary>
    public void CheckDeleteWeek(string hospital)
    {
        CheckRead(hospital);
        if (!IsAdmin) throw AppError.Forbidden("Only an admin can delete a week.");
    }

    /// <summary>A hospital's own settings (OR sessions, surgeon roster, target overrides): the group admin, or that hospital's admin.</summary>
    public void CheckHospitalSettings(string? hospital)
    {
        if (IsGroupAdmin) return;
        if (!IsAdmin) throw AppError.Forbidden("Only an admin can change settings.");
        if (string.IsNullOrWhiteSpace(hospital)) throw AppError.Forbidden("Only a group admin can change the group's settings.");
        CheckRead(hospital);
    }
}
