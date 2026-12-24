using System.Net.Http;
using System.Text.Json;
using ECDMS.Application.Geo;

namespace ECDMS.Infrastructure.Geo;

/// <summary>خدمة Geocoding via Nominatim (OpenStreetMap) — تتطلب اتصال إنترنت.</summary>
public sealed class NominatimGeocodingService : IGeocodingService
{
    private readonly HttpClient _httpClient;

    public NominatimGeocodingService(HttpClient httpClient)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
    }

    public async Task<IReadOnlyList<GeoResult>> SearchAsync(string query, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return [];
        }

        try
        {
            var url = $"https://nominatim.openstreetmap.org/search?q={Uri.EscapeDataString(query)}&format=json&limit=5&addressdetails=1";
            var response = await _httpClient.GetAsync(url, cancellationToken);
            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            using var doc = JsonDocument.Parse(json);

            var results = new List<GeoResult>();
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                if (item.TryGetProperty("lat", out var latProp) &&
                    item.TryGetProperty("lon", out var lonProp) &&
                    item.TryGetProperty("display_name", out var nameProp))
                {
                    if (double.TryParse(latProp.GetString(), out var lat) &&
                        double.TryParse(lonProp.GetString(), out var lon))
                    {
                        results.Add(new GeoResult(lat, lon, nameProp.GetString() ?? string.Empty));
                    }
                }
            }

            return results;
        }
        catch
        {
            return [];
        }
    }
}
