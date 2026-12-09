using System.Security.Claims;
using IlawAtbp.Api.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace IlawAtbp.Api;

/// <summary>Cookie session helpers. "client" mode is a tablet handed to a customer.</summary>
public static class Session
{
    public const string ModeClaim = "mode";
    public const string Staff = "staff";
    public const string Client = "client";
    public const string ShowroomPolicy = "Showroom";

    /// <summary>A missing claim counts as staff so cookies issued before client mode keep working.</summary>
    public static bool IsStaff(ClaimsPrincipal user)
    {
        var mode = user.FindFirstValue(ModeClaim);
        return mode is null || mode == Staff;
    }

    public static string DeviceKey(HttpContext http)
    {
        var header = http.Request.Headers["X-Device-Id"].ToString();
        return !string.IsNullOrWhiteSpace(header)
            ? header
            : http.Connection.RemoteIpAddress?.ToString() ?? "local";
    }

    public static Task SignInAsync(HttpContext http, Associate associate, string mode, string? sid = null)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, associate.Id.ToString()),
            new(ClaimTypes.Name, associate.Name),
            new(ClaimTypes.Role, associate.Role.ToString()),
            new("branchId", associate.BranchId.ToString()),
            new("employeeCode", associate.EmployeeCode),
            new(ModeClaim, mode),
        };
        if (sid is not null) claims.Add(new Claim(Sessions.Claim, sid));
        // Multi mode: the session belongs to the business whose address it was made at.
        if (Tenant.Current != "") claims.Add(new Claim("tenant", Tenant.Current));

        return http.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme)));
    }
}
