namespace ECDMS.Application.Geo;

/// <summary>خدمة Geocoding — تحويل عنوان نصي إلى إحداثيات (lat, lon) via Nominatim (OpenStreetMap).</summary>
public interface IGeocodingService
{
    /// <summary>بحث عن عنوان وإرجاع قائمة نتائج (lat, lon, display name).</summary>
    Task<IReadOnlyList<GeoResult>> SearchAsync(string query, CancellationToken cancellationToken = default);
}

/// <summary>نتيجة Geocoding.</summary>
public sealed record GeoResult(double Lat, double Lon, string DisplayName);
