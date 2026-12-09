using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using IlawAtbp.Api.Data;
using Microsoft.Extensions.Caching.Memory;

namespace IlawAtbp.Api.Endpoints;

/// <summary>
/// Address search for the map that sets a branch's sign-in area. Goes through the API because OpenStreetMap's Nominatim asks for
/// one request a second at most and an identifying User-Agent, which many browsers calling it directly could not honour.
/// </summary>
public static class GeocodeEndpoints
{
    public sealed record PlaceDto(string Label, double Lat, double Lng);

    static readonly SemaphoreSlim OnePerSecond = new(1, 1);
    static DateTime lastCall = DateTime.MinValue;

    public static void MapGeocodeEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/admin/geocode", async (string? q, AppDb db, ClaimsPrincipal user, IHttpClientFactory http, IMemoryCache cache, CancellationToken ct) =>
        {
            var (_, error) = await Authz.RequireAsync(db, user, ct, Perm.BranchesManage);
            if (error is not null) return error;

            var query = (q ?? "").Trim();
            if (query.Length is < 3 or > 200)
                return Results.Problem("Type at least 3 characters of an address.", statusCode: StatusCodes.Status400BadRequest);

            var key = "geocode:" + query.ToLowerInvariant();
            if (cache.TryGetValue(key, out List<PlaceDto>? hit) && hit is not null) return Results.Ok(hit);

            await OnePerSecond.WaitAsync(ct);
            try
            {
                var wait = TimeSpan.FromSeconds(1) - (DateTime.UtcNow - lastCall);
                if (wait > TimeSpan.Zero) await Task.Delay(wait, ct);
                lastCall = DateTime.UtcNow;

                using var client = http.CreateClient("nominatim");
                using var response = await client.GetAsync($"search?format=jsonv2&limit=5&q={Uri.EscapeDataString(query)}", ct);
                if (!response.IsSuccessStatusCode)
                    return Results.Problem("The address search is not available right now. Move the pin on the map instead.", statusCode: StatusCodes.Status502BadGateway);

                using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                var places = doc.RootElement.EnumerateArray()
                    .Select(e => new PlaceDto(
                        e.GetProperty("display_name").GetString() ?? "",
                        double.Parse(e.GetProperty("lat").GetString()!, CultureInfo.InvariantCulture),
                        double.Parse(e.GetProperty("lon").GetString()!, CultureInfo.InvariantCulture)))
                    .ToList();
                cache.Set(key, places, TimeSpan.FromHours(12));
                return Results.Ok(places);
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or FormatException)
            {
                return Results.Problem("The address search is not available right now. Move the pin on the map instead.", statusCode: StatusCodes.Status502BadGateway);
            }
            finally
            {
                OnePerSecond.Release();
            }
        });
    }
}
