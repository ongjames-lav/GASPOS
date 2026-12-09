namespace IlawAtbp.Api;

/// <summary>Distances on the earth for the sign-in geofence.</summary>
public static class Geo
{
    const double EarthRadiusM = 6_371_000;

    public static bool Valid(double lat, double lng) => lat is >= -90 and <= 90 && lng is >= -180 and <= 180;

    /// <summary>Great-circle distance in metres (haversine); exact enough for a radius of tens to thousands of metres.</summary>
    public static double DistanceM(double lat1, double lng1, double lat2, double lng2)
    {
        static double Rad(double d) => d * Math.PI / 180;
        var dLat = Rad(lat2 - lat1);
        var dLng = Rad(lng2 - lng1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) + Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Sin(dLng / 2) * Math.Sin(dLng / 2);
        return 2 * EarthRadiusM * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }
}
