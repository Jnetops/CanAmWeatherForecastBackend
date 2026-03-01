using System.Text.Json;
using CamAmWeatherService.Models;

namespace CamAmWeatherService.Services
{
    public class NwsApiService : INwsApiService
    {
        private readonly HttpClient _httpClient;
        private readonly ILogger<NwsApiService> _logger;
        private const string BaseUrl = "https://api.weather.gov";

        public NwsApiService(HttpClient httpClient, ILogger<NwsApiService> logger)
        {
            _httpClient = httpClient;
            _logger = logger;
            
            // Set required headers for NWS API
            _httpClient.DefaultRequestHeaders.Add("User-Agent", "CamAmWeatherService/1.0 (contact@example.com)");
            _httpClient.DefaultRequestHeaders.Add("Accept", "application/geo+json");
        }

        public async Task<List<ZoneInfo>> GetZonesByStateAsync(string state)
        {
            try
            {
                var zones = new List<ZoneInfo>();

                // Get forecast zones for the state
                var forecastZonesUrl = $"{BaseUrl}/zones?area={state}&type=forecast";
                var forecastZonesResponse = await _httpClient.GetAsync(forecastZonesUrl);
                
                if (forecastZonesResponse.IsSuccessStatusCode)
                {
                    var forecastZonesJson = await forecastZonesResponse.Content.ReadAsStringAsync();
                    var forecastZones = JsonSerializer.Deserialize<NwsZoneResponse>(forecastZonesJson, new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    });

                    if (forecastZones?.Features != null)
                    {
                        foreach (var zone in forecastZones.Features)
                        {
                            zones.Add(new ZoneInfo
                            {
                                Id = zone.Properties?.Id ?? zone.Id,
                                Name = zone.Properties?.Name ?? zone.Name,
                                State = zone.Properties?.State ?? zone.State ?? state,
                                Type = "forecast",
                                ForecastOffice = zone.Properties?.ForecastOffice
                            });
                        }
                    }
                }

                // Also get observation stations/zones if available
                var observationZonesUrl = $"{BaseUrl}/zones?area={state}&type=public";
                var observationZonesResponse = await _httpClient.GetAsync(observationZonesUrl);
                
                if (observationZonesResponse.IsSuccessStatusCode)
                {
                    var observationZonesJson = await observationZonesResponse.Content.ReadAsStringAsync();
                    var observationZones = JsonSerializer.Deserialize<NwsZoneResponse>(observationZonesJson, new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    });

                    if (observationZones?.Features != null)
                    {
                        foreach (var zone in observationZones.Features)
                        {
                            // Avoid duplicates
                            if (!zones.Any(z => z.Id == (zone.Properties?.Id ?? zone.Id)))
                            {
                                zones.Add(new ZoneInfo
                                {
                                    Id = zone.Properties?.Id ?? zone.Id,
                                    Name = zone.Properties?.Name ?? zone.Name,
                                    State = zone.Properties?.State ?? zone.State ?? state,
                                    Type = "observation",
                                    ForecastOffice = zone.Properties?.ForecastOffice
                                });
                            }
                        }
                    }
                }

                return zones.OrderBy(z => z.Name).ToList();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving zones for state {State}", state);
                throw;
            }
        }

        public async Task<ComprehensiveForecastResponse> GetComprehensiveForecastByCoordinatesAsync(double latitude, double longitude)
        {
            try
            {
                // Step 1: Get point information (includes gridpoint coordinates and astronomical data)
                var latStr = latitude.ToString("F4", System.Globalization.CultureInfo.InvariantCulture);
                var lonStr = longitude.ToString("F4", System.Globalization.CultureInfo.InvariantCulture);
                var pointUrl = $"{BaseUrl}/points/{latStr},{lonStr}";
                
                _logger.LogInformation("Requesting comprehensive point data from: {Url}", pointUrl);
                var pointResponse = await _httpClient.GetAsync(pointUrl);
                
                if (pointResponse.StatusCode == System.Net.HttpStatusCode.NotFound)
                {
                    var errorJson = await pointResponse.Content.ReadAsStringAsync();
                    _logger.LogWarning("Point not found for coordinates {Latitude}, {Longitude}. Response: {Error}", latitude, longitude, errorJson);
                    throw new HttpRequestException($"No weather data available for coordinates ({latitude}, {longitude})", null, pointResponse.StatusCode);
                }
                
                pointResponse.EnsureSuccessStatusCode();
                var pointJson = await pointResponse.Content.ReadAsStringAsync();
                
                // Extract properties from GeoJSON Feature
                using var pointDoc = JsonDocument.Parse(pointJson);
                var pointRoot = pointDoc.RootElement;
                
                if (!pointRoot.TryGetProperty("properties", out var pointPropertiesElement))
                {
                    throw new InvalidOperationException("Invalid point response: missing 'properties'");
                }
                
                var pointProperties = JsonSerializer.Deserialize<NwsPointProperties>(
                    pointPropertiesElement.GetRawText(),
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                
                if (pointProperties == null || pointProperties.GridX == null || pointProperties.GridY == null || string.IsNullOrEmpty(pointProperties.GridId))
                {
                    throw new InvalidOperationException("Invalid point response: missing grid coordinates");
                }
                
                var locationName = $"{pointProperties.RelativeLocation?.Properties?.City ?? "Unknown"}, {pointProperties.RelativeLocation?.Properties?.State ?? "Unknown"}";
                
                // Step 2: Get daily forecast (12-hour periods, can extend to 10+ days)
                if (string.IsNullOrEmpty(pointProperties.Forecast))
                {
                    throw new InvalidOperationException("Forecast URL not available");
                }
                
                var forecastResponse = await _httpClient.GetAsync(pointProperties.Forecast);
                forecastResponse.EnsureSuccessStatusCode();
                var forecastJson = await forecastResponse.Content.ReadAsStringAsync();
                
                // Extract properties from GeoJSON Feature
                using var forecastDoc = JsonDocument.Parse(forecastJson);
                var forecastRoot = forecastDoc.RootElement;
                
                if (!forecastRoot.TryGetProperty("properties", out var forecastPropertiesElement))
                {
                    throw new InvalidOperationException("Invalid forecast response: missing 'properties'");
                }
                
                // Deserialize the properties - the structure should match NwsGridpointForecastProperties
                var gridpointForecastProperties = JsonSerializer.Deserialize<NwsGridpointForecastProperties>(
                    forecastPropertiesElement.GetRawText(),
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                
                if (gridpointForecastProperties == null)
                {
                    _logger.LogError("Failed to deserialize gridpoint forecast properties. Raw JSON: {Json}", forecastPropertiesElement.GetRawText().Substring(0, Math.Min(1000, forecastPropertiesElement.GetRawText().Length)));
                    throw new InvalidOperationException("Failed to deserialize gridpoint forecast properties");
                }
                
                var gridpointForecast = new NwsGridpointForecastResponse
                {
                    Properties = gridpointForecastProperties
                };
                
                _logger.LogInformation("Deserialized gridpoint forecast - Periods count: {Count}, Updated: {Updated}",
                    gridpointForecast.Properties.Periods?.Length ?? 0, 
                    gridpointForecast.Properties.Updated);
                
                if (gridpointForecast.Properties.Periods == null || gridpointForecast.Properties.Periods.Length == 0)
                {
                    _logger.LogError("Gridpoint forecast has no periods. Periods null: {PeriodsNull}. Checking raw JSON for 'periods' property...", 
                        gridpointForecast.Properties.Periods == null);
                    
                    // Check if periods exist in raw JSON (case-sensitive)
                    if (forecastPropertiesElement.TryGetProperty("periods", out var periodsElement))
                    {
                        _logger.LogInformation("Found 'periods' in JSON - Type: {Type}, Count: {Count}", periodsElement.ValueKind, periodsElement.GetArrayLength());
                    }
                    else
                    {
                        // Try case-insensitive search
                        var periodsFound = false;
                        foreach (var prop in forecastPropertiesElement.EnumerateObject())
                        {
                            if (prop.Name.Equals("periods", StringComparison.OrdinalIgnoreCase))
                            {
                                periodsElement = prop.Value;
                                _logger.LogInformation("Found 'periods' (case-insensitive) in JSON - Type: {Type}, Count: {Count}", periodsElement.ValueKind, periodsElement.GetArrayLength());
                                periodsFound = true;
                                break;
                            }
                        }
                        
                        if (!periodsFound)
                        {
                            _logger.LogError("No 'periods' property found in forecast properties. Available properties: {Props}",
                                string.Join(", ", forecastPropertiesElement.EnumerateObject().Select(p => p.Name)));
                        }
                    }
                }
                
                // Step 3: Get hourly forecast
                NwsHourlyForecastResponse? hourlyForecast = null;
                if (!string.IsNullOrEmpty(pointProperties.ForecastHourly))
                {
                    var hourlyResponse = await _httpClient.GetAsync(pointProperties.ForecastHourly);
                    if (hourlyResponse.IsSuccessStatusCode)
                    {
                        var hourlyJson = await hourlyResponse.Content.ReadAsStringAsync();
                        hourlyForecast = JsonSerializer.Deserialize<NwsHourlyForecastResponse>(
                            hourlyJson,
                            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                        
                        _logger.LogInformation("Deserialized hourly forecast - Periods count: {Count}",
                            hourlyForecast?.Properties?.Periods?.Length ?? 0);
                    }
                }
                
                // Step 4: Get raw gridpoint data for additional metrics (precipitation, max/min temps, etc.)
                var gridpointUrl = $"{BaseUrl}/gridpoints/{pointProperties.GridId}/{pointProperties.GridX},{pointProperties.GridY}";
                var gridpointResponse = await _httpClient.GetAsync(gridpointUrl);
                NwsGridpointResponse? gridpointData = null;
                
                if (gridpointResponse.IsSuccessStatusCode)
                {
                    var gridpointJson = await gridpointResponse.Content.ReadAsStringAsync();
                    gridpointData = JsonSerializer.Deserialize<NwsGridpointResponse>(
                        gridpointJson,
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                }
                
                // Step 5: Get current conditions from observation stations
                CurrentConditions? currentConditions = null;
                if (!string.IsNullOrEmpty(pointProperties.ObservationStations))
                {
                    try
                    {
                        currentConditions = await GetCurrentConditionsFromStationsAsync(pointProperties.ObservationStations);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Failed to get current conditions from observation stations");
                    }
                }
                
                // Step 6: Aggregate all data into comprehensive 10-day forecast
                return BuildComprehensiveForecast(
                    locationName,
                    pointProperties,
                    gridpointForecast,
                    hourlyForecast,
                    gridpointData,
                    currentConditions);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving comprehensive forecast for coordinates {Latitude}, {Longitude}", latitude, longitude);
                throw;
            }
        }

        public async Task<ComprehensiveForecastResponse> GetComprehensiveForecastByZoneAsync(string zoneId)
        {
            try
            {
                // Get zone information first
                string zoneName = zoneId;
                NwsZoneProperties? zoneProperties = null;
                
                try
                {
                    var zoneUrl = $"{BaseUrl}/zones/forecast/{zoneId}";
                    var zoneResponse = await _httpClient.GetAsync(zoneUrl);
                    if (zoneResponse.IsSuccessStatusCode)
                    {
                        var zoneJson = await zoneResponse.Content.ReadAsStringAsync();
                        using var zoneDoc = JsonDocument.Parse(zoneJson);
                        var zoneRoot = zoneDoc.RootElement;
                        
                        if (zoneRoot.TryGetProperty("properties", out var zonePropertiesElement))
                        {
                            var zoneData = JsonSerializer.Deserialize<NwsZoneResponse>(
                                zoneJson,
                                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                            zoneProperties = zoneData?.Features?.FirstOrDefault()?.Properties;
                            zoneName = zoneProperties?.Name ?? zoneId;
                        }
                    }
                }
                catch
                {
                    _logger.LogWarning("Could not retrieve zone info for {ZoneId}, proceeding with forecast only", zoneId);
                }
                
                // Get zone forecast
                var forecastUrl = $"{BaseUrl}/zones/forecast/{zoneId}/forecast";
                var forecastResponse = await _httpClient.GetAsync(forecastUrl);
                forecastResponse.EnsureSuccessStatusCode();
                
                var forecastJson = await forecastResponse.Content.ReadAsStringAsync();
                using var forecastDoc = JsonDocument.Parse(forecastJson);
                var forecastRoot = forecastDoc.RootElement;
                
                if (!forecastRoot.TryGetProperty("properties", out var forecastPropertiesElement))
                {
                    _logger.LogError("No 'properties' element found in zone forecast response for {ZoneId}. JSON: {Json}", zoneId, forecastJson);
                    throw new InvalidOperationException("Invalid zone forecast response: missing 'properties'");
                }
                
                var propertiesJson = forecastPropertiesElement.GetRawText();
                
                // Deserialize the properties directly into our model
                var properties = JsonSerializer.Deserialize<NwsZoneForecastProperties>(
                    propertiesJson,
                    new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    });
                
                if (properties == null)
                {
                    _logger.LogError("Failed to deserialize zone forecast properties for {ZoneId}. Properties JSON: {Json}", zoneId, propertiesJson);
                    throw new InvalidOperationException("Failed to deserialize zone forecast properties");
                }
                
                _logger.LogInformation("Deserialized zone forecast - Zone: {Zone}, Updated: {Updated}, Periods count: {Count}",
                    properties.Zone, properties.Updated, properties.Periods?.Length ?? 0);
                
                var zoneForecast = new NwsZoneForecastResponse
                {
                    Properties = properties
                };
                
                // Get coordinates from observation stations to fetch comprehensive data
                double? latitude = null;
                double? longitude = null;
                NwsPointProperties? pointProperties = null;
                NwsGridpointForecastResponse? gridpointForecast = null;
                NwsHourlyForecastResponse? hourlyForecast = null;
                NwsGridpointResponse? gridpointData = null;
                CurrentConditions? currentConditions = null;
                
                // CRITICAL: Get coordinates using the direct zone stations endpoint
                // This is more reliable than using the observationStations URL from zone properties
                try
                {
                    _logger.LogInformation("Attempting to get coordinates from zone stations endpoint for zone {ZoneId}", zoneId);
                    
                    // Use the direct endpoint: /zones/forecast/{zoneId}/stations
                    var zoneStationsUrl = $"{BaseUrl}/zones/forecast/{zoneId}/stations";
                    var stationsResponse = await _httpClient.GetAsync(zoneStationsUrl);
                    
                    if (stationsResponse.IsSuccessStatusCode)
                    {
                        var stationsJson = await stationsResponse.Content.ReadAsStringAsync();
                        _logger.LogInformation("Zone stations response length: {Length} chars", stationsJson.Length);
                        
                        using var stationsDoc = JsonDocument.Parse(stationsJson);
                        var stationsRoot = stationsDoc.RootElement;
                        
                        // Try to get coordinates from first station's geometry
                        if (stationsRoot.TryGetProperty("features", out var features))
                        {
                            var featureCount = features.GetArrayLength();
                            _logger.LogInformation("Found {Count} station features for zone {ZoneId}", featureCount, zoneId);
                            
                            foreach (var feature in features.EnumerateArray())
                            {
                                if (feature.TryGetProperty("geometry", out var geometry))
                                {
                                    // Check geometry type
                                    var geomType = geometry.TryGetProperty("type", out var typeProp) ? typeProp.GetString() : null;
                                    
                                    // Check if it's a Point geometry
                                    if (geomType == "Point" && geometry.TryGetProperty("coordinates", out var coordinates))
                                    {
                                        var coords = coordinates.EnumerateArray().ToList();
                                        if (coords.Count >= 2 &&
                                            coords[0].ValueKind == System.Text.Json.JsonValueKind.Number &&
                                            coords[1].ValueKind == System.Text.Json.JsonValueKind.Number)
                                        {
                                            // GeoJSON format is [longitude, latitude]
                                            longitude = coords[0].GetDouble();
                                            latitude = coords[1].GetDouble();
                                            _logger.LogInformation("SUCCESS: Extracted coordinates from zone station: {Latitude}, {Longitude}", latitude, longitude);
                                            break;
                                        }
                                    }
                                }
                            }
                        }
                        else
                        {
                            _logger.LogWarning("No 'features' property in zone stations response for {ZoneId}. Root properties: {Props}", 
                                zoneId, string.Join(", ", stationsRoot.EnumerateObject().Select(p => p.Name)));
                        }
                    }
                    else
                    {
                        var errorContent = await stationsResponse.Content.ReadAsStringAsync();
                        _logger.LogWarning("Failed to get zone stations for {ZoneId}: {StatusCode}, Response: {Error}", 
                            zoneId, stationsResponse.StatusCode, errorContent);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Exception getting coordinates from zone stations for {ZoneId}", zoneId);
                }
                
                // If we still don't have coordinates, try the observationStations URL as fallback
                if (!latitude.HasValue || !longitude.HasValue)
                {
                    _logger.LogInformation("Trying fallback: observationStations URL for zone {ZoneId}", zoneId);
                    
                    if (!string.IsNullOrEmpty(zoneProperties?.ObservationStations))
                    {
                        try
                        {
                            var stationsResponse = await _httpClient.GetAsync(zoneProperties.ObservationStations);
                            if (stationsResponse.IsSuccessStatusCode)
                            {
                                var stationsJson = await stationsResponse.Content.ReadAsStringAsync();
                                using var stationsDoc = JsonDocument.Parse(stationsJson);
                                var stationsRoot = stationsDoc.RootElement;
                                
                                if (stationsRoot.TryGetProperty("features", out var features))
                                {
                                    foreach (var feature in features.EnumerateArray())
                                    {
                                        if (feature.TryGetProperty("geometry", out var geometry) &&
                                            geometry.TryGetProperty("type", out var geomType) &&
                                            geomType.GetString() == "Point" &&
                                            geometry.TryGetProperty("coordinates", out var coordinates))
                                        {
                                            var coords = coordinates.EnumerateArray().ToList();
                                            if (coords.Count >= 2 &&
                                                coords[0].ValueKind == System.Text.Json.JsonValueKind.Number &&
                                                coords[1].ValueKind == System.Text.Json.JsonValueKind.Number)
                                            {
                                                longitude = coords[0].GetDouble();
                                                latitude = coords[1].GetDouble();
                                                _logger.LogInformation("SUCCESS (fallback): Extracted coordinates: {Latitude}, {Longitude}", latitude, longitude);
                                                break;
                                            }
                                        }
                                    }
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            _logger.LogWarning(ex, "Fallback coordinate extraction also failed for zone {ZoneId}", zoneId);
                        }
                    }
                }
                
                // Final check
                if (!latitude.HasValue || !longitude.HasValue)
                {
                    _logger.LogError("CRITICAL: Could not extract coordinates for zone {ZoneId} using any method. Zone will have limited data.", zoneId);
                }
                
                // If we got coordinates, fetch comprehensive data like we do for coordinate queries
                if (latitude.HasValue && longitude.HasValue)
                {
                    try
                    {
                        // Get point data (for astronomical data)
                        var latStr = latitude.Value.ToString("F4", System.Globalization.CultureInfo.InvariantCulture);
                        var lonStr = longitude.Value.ToString("F4", System.Globalization.CultureInfo.InvariantCulture);
                        var pointUrl = $"{BaseUrl}/points/{latStr},{lonStr}";
                        var pointResponse = await _httpClient.GetAsync(pointUrl);
                        
                        if (pointResponse.IsSuccessStatusCode)
                        {
                            var pointJson = await pointResponse.Content.ReadAsStringAsync();
                            using var pointDoc = JsonDocument.Parse(pointJson);
                            var pointRoot = pointDoc.RootElement;
                            
                            if (pointRoot.TryGetProperty("properties", out var pointPropertiesElement))
                            {
                                pointProperties = JsonSerializer.Deserialize<NwsPointProperties>(
                                    pointPropertiesElement.GetRawText(),
                                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                                
                                // Get gridpoint forecast
                                if (!string.IsNullOrEmpty(pointProperties?.Forecast))
                                {
                                    var gridpointForecastResponse = await _httpClient.GetAsync(pointProperties.Forecast);
                                    if (gridpointForecastResponse.IsSuccessStatusCode)
                                    {
                                        var gridpointForecastJson = await gridpointForecastResponse.Content.ReadAsStringAsync();
                                        using var gridpointForecastDoc = JsonDocument.Parse(gridpointForecastJson);
                                        var gridpointForecastRoot = gridpointForecastDoc.RootElement;
                                        
                                        if (gridpointForecastRoot.TryGetProperty("properties", out var gridpointForecastPropsElement))
                                        {
                                            var gridpointForecastProps = JsonSerializer.Deserialize<NwsGridpointForecastProperties>(
                                                gridpointForecastPropsElement.GetRawText(),
                                                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                                            
                                            if (gridpointForecastProps != null)
                                            {
                                                gridpointForecast = new NwsGridpointForecastResponse
                                                {
                                                    Properties = gridpointForecastProps
                                                };
                                            }
                                        }
                                    }
                                }
                                
                                // Get hourly forecast
                                if (!string.IsNullOrEmpty(pointProperties?.ForecastHourly))
                                {
                                    var hourlyResponse = await _httpClient.GetAsync(pointProperties.ForecastHourly);
                                    if (hourlyResponse.IsSuccessStatusCode)
                                    {
                                        var hourlyJson = await hourlyResponse.Content.ReadAsStringAsync();
                                        hourlyForecast = JsonSerializer.Deserialize<NwsHourlyForecastResponse>(
                                            hourlyJson,
                                            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                                    }
                                }
                                
                                // Get gridpoint raw data
                                if (pointProperties?.GridId != null && pointProperties.GridX != null && pointProperties.GridY != null)
                                {
                                    var gridpointUrl = $"{BaseUrl}/gridpoints/{pointProperties.GridId}/{pointProperties.GridX},{pointProperties.GridY}";
                                    var gridpointResponse = await _httpClient.GetAsync(gridpointUrl);
                                    
                                    if (gridpointResponse.IsSuccessStatusCode)
                                    {
                                        var gridpointJson = await gridpointResponse.Content.ReadAsStringAsync();
                                        gridpointData = JsonSerializer.Deserialize<NwsGridpointResponse>(
                                            gridpointJson,
                                            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                                    }
                                }
                                
                                // Get current conditions
                                if (!string.IsNullOrEmpty(pointProperties?.ObservationStations))
                                {
                                    currentConditions = await GetCurrentConditionsFromStationsAsync(pointProperties.ObservationStations);
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Could not fetch comprehensive data using coordinates from zone {ZoneId}", zoneId);
                    }
                }
                
                // Log what we got
                _logger.LogInformation("Zone {ZoneId} - HasCoordinates: {HasCoords} ({Lat}, {Lon}), GridpointForecast: {HasForecast} (Periods: {ForecastPeriods}), GridpointData: {HasData}, PointProperties: {HasPoint}, HourlyForecast: {HasHourly} (Periods: {HourlyPeriods}), CurrentConditions: {HasCurrent}",
                    zoneId, 
                    latitude.HasValue && longitude.HasValue, latitude, longitude, 
                    gridpointForecast != null, gridpointForecast?.Properties?.Periods?.Length ?? 0,
                    gridpointData != null, 
                    pointProperties != null, 
                    hourlyForecast != null, hourlyForecast?.Properties?.Periods?.Length ?? 0,
                    currentConditions != null);
                
                // CRITICAL FIX: If we have coordinates and pointProperties, ALWAYS use BuildComprehensiveForecast
                // This ensures we get astronomical data, gridpoint data extraction, hourly forecasts, etc.
                // Even if gridpointForecast periods are empty, we can still use gridpointData for enrichment
                if (latitude.HasValue && longitude.HasValue && pointProperties != null)
                {
                    // ALWAYS use BuildComprehensiveForecast when we have coordinates
                    // It will handle empty periods gracefully and still extract gridpoint data
                    _logger.LogInformation("Zone {ZoneId} has coordinates - using BuildComprehensiveForecast (same as coordinate query)", zoneId);
                    return BuildComprehensiveForecast(
                        zoneName,
                        pointProperties,
                        gridpointForecast, // Can be null - BuildComprehensiveForecast will handle it
                        hourlyForecast,
                        gridpointData,
                        currentConditions);
                }
                
                _logger.LogWarning("Zone {ZoneId} has NO coordinates - cannot get gridpoint data. Using zone forecast only.", zoneId);
                // Fall back to zone forecast parsing without gridpoint data
                return await BuildComprehensiveForecastFromZone(zoneName, zoneForecast, zoneProperties, null, null, currentConditions, null);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving comprehensive forecast for zone {ZoneId}", zoneId);
                throw;
            }
        }

        private ComprehensiveForecastResponse BuildComprehensiveForecast(
            string location,
            NwsPointProperties? pointProperties,
            NwsGridpointForecastResponse? forecast,
            NwsHourlyForecastResponse? hourlyForecast,
            NwsGridpointResponse? gridpointData,
            CurrentConditions? currentConditions = null)
        {
            var response = new ComprehensiveForecastResponse
            {
                Location = location,
                Updated = forecast?.Properties?.Updated,
                CurrentConditions = currentConditions ?? new CurrentConditions(),
                DailyForecasts = new List<DailyForecastDetail>(),
                HourlyForecasts = new List<HourlyForecastDetail>(),
                AstronomicalData = new AstronomicalData()
            };
            
            // Extract astronomical data
            if (pointProperties?.AstronomicalData != null)
            {
                try
                {
                    if (!string.IsNullOrEmpty(pointProperties.AstronomicalData.Sunrise))
                        response.AstronomicalData.Sunrise = DateTime.Parse(pointProperties.AstronomicalData.Sunrise);
                    if (!string.IsNullOrEmpty(pointProperties.AstronomicalData.Sunset))
                        response.AstronomicalData.Sunset = DateTime.Parse(pointProperties.AstronomicalData.Sunset);
                    if (!string.IsNullOrEmpty(pointProperties.AstronomicalData.CivilTwilightBegin))
                        response.AstronomicalData.CivilTwilightBegin = DateTime.Parse(pointProperties.AstronomicalData.CivilTwilightBegin);
                    if (!string.IsNullOrEmpty(pointProperties.AstronomicalData.CivilTwilightEnd))
                        response.AstronomicalData.CivilTwilightEnd = DateTime.Parse(pointProperties.AstronomicalData.CivilTwilightEnd);
                }
                catch { }
            }
            
            // Build 10-day daily forecast from periods
            _logger.LogInformation("Building comprehensive forecast - Forecast: {HasForecast}, Properties: {HasProps}, Periods: {Count}, Hourly periods: {HourlyCount}, GridpointData: {HasGridpoint}",
                forecast != null, forecast?.Properties != null, forecast?.Properties?.Periods?.Length ?? 0, 
                hourlyForecast?.Properties?.Periods?.Length ?? 0, gridpointData != null);
            
            // CRITICAL: If we have no forecast periods but we have gridpointData, we can still build forecasts
            // by using the gridpoint raw data directly (maxTemperature, minTemperature layers)
            if (forecast?.Properties?.Periods == null || forecast.Properties.Periods.Length == 0)
            {
                _logger.LogWarning("No forecast periods available. Forecast null: {ForecastNull}, Properties null: {PropsNull}, Periods null: {PeriodsNull}. Will try to use gridpoint raw data if available.",
                    forecast == null, forecast?.Properties == null, forecast?.Properties?.Periods == null);
                
                // If we have gridpointData, we can still build daily forecasts from raw data layers
                if (gridpointData != null && gridpointData.Properties?.AdditionalProperties != null)
                {
                    _logger.LogInformation("Building daily forecasts from gridpoint raw data layers");
                    BuildDailyForecastsFromGridpointData(response, gridpointData, pointProperties);
                }
                // If we don't have gridpointData either, we can't build forecasts - return empty
                return response;
            }
            
            if (forecast.Properties.Periods.Length > 0)
            {
                var dailyGroups = forecast.Properties.Periods
                    .GroupBy(p => 
                    {
                        if (!string.IsNullOrEmpty(p.StartTime) && DateTime.TryParse(p.StartTime, out var start))
                            return start.Date;
                        return DateTime.Today;
                    })
                    .OrderBy(g => g.Key)
                    .Take(10)
                    .ToList();
                
                _logger.LogInformation("Grouped {PeriodCount} periods into {DayCount} days", 
                    forecast.Properties.Periods.Length, dailyGroups.Count);
                
                foreach (var dayGroup in dailyGroups)
                {
                    var dayPeriods = dayGroup.OrderBy(p => p.Number).ToList();
                    var dayPeriod = dayGroup.FirstOrDefault(p => p.IsDaytime) ?? dayPeriods.First();
                    var nightPeriod = dayGroup.FirstOrDefault(p => !p.IsDaytime);
                    
                    if (dayPeriod == null)
                    {
                        _logger.LogWarning("No day period found for date {Date}", dayGroup.Key);
                        continue;
                    }
                    
                    DateTime? startTime = null;
                    DateTime? endTime = null;
                    try
                    {
                        if (!string.IsNullOrEmpty(dayPeriod.StartTime))
                            startTime = DateTime.Parse(dayPeriod.StartTime);
                        if (!string.IsNullOrEmpty(nightPeriod?.EndTime ?? dayPeriod.EndTime))
                            endTime = DateTime.Parse(nightPeriod?.EndTime ?? dayPeriod.EndTime ?? "");
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Failed to parse dates for period {PeriodNumber}", dayPeriod.Number);
                    }
                    
                    // Get additional data from gridpoint raw data for this day
                    var maxTemp = GetMaxTemperatureForDate(gridpointData, dayGroup.Key);
                    var minTemp = GetMinTemperatureForDate(gridpointData, dayGroup.Key);
                    
                    // Get precipitation chance from gridpoint data (more reliable than forecast periods)
                    var precipChanceFromGridpoint = GetPrecipitationChanceForDate(gridpointData, dayGroup.Key);
                    var precipChance = precipChanceFromGridpoint ?? dayPeriod.ProbabilityOfPrecipitation ?? nightPeriod?.ProbabilityOfPrecipitation;
                    
                    var precipAmount = GetPrecipitationForDate(gridpointData, dayGroup.Key);
                    var humidity = GetRelativeHumidityForDate(gridpointData, dayGroup.Key)
                        ?? dayPeriod.RelativeHumidity ?? nightPeriod?.RelativeHumidity;
                    var uvIndex = GetUvIndexForDate(gridpointData, dayGroup.Key);
                    
                    response.DailyForecasts.Add(new DailyForecastDetail
                    {
                        Date = dayGroup.Key,
                        DayName = dayGroup.Key.ToString("ddd"),
                        HighTemperature = maxTemp ?? (dayPeriod.IsDaytime ? dayPeriod.Temperature : nightPeriod?.Temperature),
                        LowTemperature = minTemp ?? (nightPeriod?.Temperature ?? (dayPeriod.IsDaytime ? null : dayPeriod.Temperature)),
                        TemperatureUnit = dayPeriod.TemperatureUnit ?? "F",
                        PrecipitationChance = precipChance,
                        PrecipitationAmount = precipAmount?.Value,
                        PrecipitationUnit = precipAmount?.UnitCode,
                        RelativeHumidity = humidity,
                        UvIndex = uvIndex?.Value != null ? (int?)Math.Round(uvIndex.Value.Value) : null,
                        UvIndexDescription = uvIndex?.Value != null ? GetUvIndexDescription(uvIndex.Value.Value) : null,
                        Wind = new WindInfo
                        {
                            Speed = ExtractWindSpeedValue(dayPeriod.WindSpeed),
                            SpeedUnit = "mph",
                            Direction = dayPeriod.WindDirection,
                            Gust = ExtractWindSpeedValue(dayPeriod.WindGust)
                        },
                        Condition = dayPeriod.ShortForecast,
                        ShortForecast = dayPeriod.ShortForecast,
                        DetailedForecast = dayPeriod.DetailedForecast,
                        Icon = dayPeriod.Icon,
                        Sunrise = response.AstronomicalData?.Sunrise,
                        Sunset = response.AstronomicalData?.Sunset
                    });
                }
            }
            
            // Build hourly forecast
            if (hourlyForecast?.Properties?.Periods != null && hourlyForecast.Properties.Periods.Length > 0)
            {
                _logger.LogInformation("Building {Count} hourly forecasts", hourlyForecast.Properties.Periods.Length);
                
                foreach (var period in hourlyForecast.Properties.Periods.Take(48))
                {
                    DateTime? startTime = null;
                    DateTime? endTime = null;
                    try
                    {
                        if (!string.IsNullOrEmpty(period.StartTime))
                            startTime = DateTime.Parse(period.StartTime);
                        if (!string.IsNullOrEmpty(period.EndTime))
                            endTime = DateTime.Parse(period.EndTime);
                    }
                    catch { }
                    
                    if (startTime.HasValue)
                    {
                        var hourlyPrecipChance = GetPrecipitationChanceForTime(gridpointData, startTime.Value)
                            ?? period.ProbabilityOfPrecipitation;
                        
                        var dewpointF = period.Dewpoint.HasValue
                            ? (int)Math.Round(CelsiusToFahrenheit(period.Dewpoint.Value))
                            : (int?)null;
                        
                        response.HourlyForecasts.Add(new HourlyForecastDetail
                        {
                            StartTime = startTime.Value,
                            EndTime = endTime ?? startTime.Value.AddHours(1),
                            Temperature = period.Temperature,
                            TemperatureUnit = period.TemperatureUnit,
                            Dewpoint = dewpointF,
                            RelativeHumidity = period.RelativeHumidity,
                            PrecipitationChance = hourlyPrecipChance,
                            Wind = new WindInfo
                            {
                                Speed = ExtractWindSpeedValue(period.WindSpeed),
                                SpeedUnit = "mph",
                                Direction = period.WindDirection,
                                Gust = ExtractWindSpeedValue(period.WindGust)
                            },
                            Condition = period.ShortForecast,
                            ShortForecast = period.ShortForecast,
                            Icon = period.Icon,
                            IsDaytime = period.IsDaytime
                        });
                    }
                }
            }
            else
            {
                _logger.LogWarning("No hourly forecast periods available! HourlyForecast null: {HourlyNull}, Properties null: {PropsNull}, Periods null: {PeriodsNull}",
                    hourlyForecast == null, hourlyForecast?.Properties == null, hourlyForecast?.Properties?.Periods == null);
            }
            
            _logger.LogInformation("Final comprehensive forecast response - Location: {Location}, Daily: {DailyCount}, Hourly: {HourlyCount}, CurrentConditions: {HasCurrent}, Astronomical: {HasAstro}",
                location, response.DailyForecasts?.Count ?? 0, response.HourlyForecasts?.Count ?? 0, 
                response.CurrentConditions != null, response.AstronomicalData != null);
            
            return response;
        }

        private async Task<ComprehensiveForecastResponse> BuildComprehensiveForecastFromZone(
            string location,
            NwsZoneForecastResponse? zoneForecast,
            NwsZoneProperties? zoneProperties,
            NwsPointProperties? pointProperties = null,
            NwsGridpointResponse? gridpointData = null,
            CurrentConditions? currentConditions = null,
            NwsHourlyForecastResponse? hourlyForecast = null)
        {
            var response = new ComprehensiveForecastResponse
            {
                Location = location,
                Updated = zoneForecast?.Properties?.Updated,
                CurrentConditions = currentConditions ?? new CurrentConditions(),
                DailyForecasts = new List<DailyForecastDetail>(),
                HourlyForecasts = new List<HourlyForecastDetail>(),
                AstronomicalData = new AstronomicalData()
            };
            
            // Extract astronomical data if available
            if (pointProperties?.AstronomicalData != null)
            {
                try
                {
                    if (!string.IsNullOrEmpty(pointProperties.AstronomicalData.Sunrise))
                        response.AstronomicalData.Sunrise = DateTime.Parse(pointProperties.AstronomicalData.Sunrise);
                    if (!string.IsNullOrEmpty(pointProperties.AstronomicalData.Sunset))
                        response.AstronomicalData.Sunset = DateTime.Parse(pointProperties.AstronomicalData.Sunset);
                    if (!string.IsNullOrEmpty(pointProperties.AstronomicalData.CivilTwilightBegin))
                        response.AstronomicalData.CivilTwilightBegin = DateTime.Parse(pointProperties.AstronomicalData.CivilTwilightBegin);
                    if (!string.IsNullOrEmpty(pointProperties.AstronomicalData.CivilTwilightEnd))
                        response.AstronomicalData.CivilTwilightEnd = DateTime.Parse(pointProperties.AstronomicalData.CivilTwilightEnd);
                }
                catch { }
            }
            
            if (zoneForecast == null)
            {
                _logger.LogWarning("zoneForecast is null in BuildComprehensiveForecastFromZone for location {Location}", location);
                return response;
            }
            
            if (zoneForecast.Properties == null)
            {
                _logger.LogWarning("zoneForecast.Properties is null in BuildComprehensiveForecastFromZone for location {Location}", location);
                return response;
            }
            
            if (zoneForecast.Properties.Periods == null)
            {
                _logger.LogWarning("zoneForecast.Properties.Periods is null in BuildComprehensiveForecastFromZone for location {Location}", location);
                return response;
            }
            
            _logger.LogInformation("Building comprehensive forecast from {Count} zone periods for location {Location}", 
                zoneForecast.Properties.Periods.Length, location);
            
            // Build daily forecasts from zone periods (text-based, limited data)
            // Group day/night periods together
            if (zoneForecast.Properties.Periods != null)
            {
                var periods = zoneForecast.Properties.Periods.Take(20).ToList();
                var dailyGroups = new Dictionary<DateTime, List<NwsZoneForecastPeriod>>();
                
                foreach (var period in periods)
                {
                    // Determine date from period name
                    var date = DateTime.Today;
                    var periodName = period.Name ?? "";
                    
                    // Try to extract day name and determine date
                    if (periodName.Contains("Tonight", StringComparison.OrdinalIgnoreCase) ||
                        periodName.Contains("Overnight", StringComparison.OrdinalIgnoreCase))
                    {
                        date = DateTime.Today;
                    }
                    else if (periodName.Contains("Today", StringComparison.OrdinalIgnoreCase))
                    {
                        date = DateTime.Today;
                    }
                    else
                    {
                        // Try to parse day name (Sunday, Monday, etc.)
                        var dayNames = new[] { "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday" };
                        foreach (var dayName in dayNames)
                        {
                            if (periodName.Contains(dayName, StringComparison.OrdinalIgnoreCase))
                            {
                                var dayOfWeek = (DayOfWeek)Array.IndexOf(dayNames, dayName);
                                var daysUntil = ((int)dayOfWeek - (int)DateTime.Today.DayOfWeek + 7) % 7;
                                if (daysUntil == 0 && !periodName.Contains("Night", StringComparison.OrdinalIgnoreCase))
                                    daysUntil = 7; // Next week
                                date = DateTime.Today.AddDays(daysUntil);
                                break;
                            }
                        }
                        
                        // Fallback: estimate from period number
                        if (date == DateTime.Today && period.Number > 1)
                        {
                            date = DateTime.Today.AddDays((period.Number - 1) / 2);
                        }
                    }
                    
                    if (!dailyGroups.ContainsKey(date))
                        dailyGroups[date] = new List<NwsZoneForecastPeriod>();
                    
                    dailyGroups[date].Add(period);
                }
                
                // Build daily forecasts from grouped periods
                foreach (var dayGroup in dailyGroups.OrderBy(g => g.Key).Take(10))
                {
                    var dayPeriods = dayGroup.Value.OrderBy(p => p.Number).ToList();
                    var dayPeriod = dayPeriods.FirstOrDefault(p => 
                        (!p.Name?.Contains("Night", StringComparison.OrdinalIgnoreCase) ?? true) &&
                        (!p.Name?.Contains("Tonight", StringComparison.OrdinalIgnoreCase) ?? true));
                    var nightPeriod = dayPeriods.FirstOrDefault(p => 
                        p.Name?.Contains("Night", StringComparison.OrdinalIgnoreCase) == true ||
                        p.Name?.Contains("Tonight", StringComparison.OrdinalIgnoreCase) == true ||
                        p.Name?.Contains("Overnight", StringComparison.OrdinalIgnoreCase) == true);
                    
                    // Extract data from all periods for this day
                    int? highTemp = null;
                    int? lowTemp = null;
                    int? precipChance = null;
                    WindInfo? wind = null;
                    string? condition = null;
                    string? detailedForecast = null;
                    
                    // Get additional data from gridpoint raw data if available
                    int? humidity = null;
                    QuantitativeValue? uvIndex = null;
                    QuantitativeValue? precipAmount = null;
                    
                    if (gridpointData != null)
                    {
                        humidity = GetRelativeHumidityForDate(gridpointData, dayGroup.Key);
                        uvIndex = GetUvIndexForDate(gridpointData, dayGroup.Key);
                        precipAmount = GetPrecipitationForDate(gridpointData, dayGroup.Key);
                        
                        // Get precipitation chance from gridpoint data if not found in text
                        if (precipChance == null)
                        {
                            precipChance = GetPrecipitationChanceForDate(gridpointData, dayGroup.Key);
                        }
                    }
                    
                    foreach (var period in dayPeriods)
                    {
                        if (!string.IsNullOrEmpty(period.DetailedForecast))
                        {
                            // Extract temperatures
                            var tempMatches = System.Text.RegularExpressions.Regex.Matches(
                                period.DetailedForecast,
                                @"(?:Highs?|Lows?)\s+(\d+)\s+to\s+(\d+)",
                                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                            
                            foreach (System.Text.RegularExpressions.Match match in tempMatches)
                            {
                                if (int.TryParse(match.Groups[1].Value, out var temp1) &&
                                    int.TryParse(match.Groups[2].Value, out var temp2))
                                {
                                    if (match.Value.Contains("High", StringComparison.OrdinalIgnoreCase))
                                        highTemp = highTemp.HasValue ? Math.Max(highTemp.Value, Math.Max(temp1, temp2)) : Math.Max(temp1, temp2);
                                    else if (match.Value.Contains("Low", StringComparison.OrdinalIgnoreCase))
                                        lowTemp = lowTemp.HasValue ? Math.Min(lowTemp.Value, Math.Min(temp1, temp2)) : Math.Min(temp1, temp2);
                                }
                            }
                            
                            // Extract precipitation chance
                            var precipMatch = System.Text.RegularExpressions.Regex.Match(
                                period.DetailedForecast,
                                @"(\d+)\s*percent.*(?:chance|precipitation|rain|snow)",
                                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                            
                            if (precipMatch.Success && int.TryParse(precipMatch.Groups[1].Value, out var chance))
                            {
                                precipChance = precipChance.HasValue ? Math.Max(precipChance.Value, chance) : chance;
                            }
                            
                            // Extract wind information
                            var windMatch = System.Text.RegularExpressions.Regex.Match(
                                period.DetailedForecast,
                                @"(\w+(?:\s+\w+)?)\s+winds?\s+(\d+)\s+to\s+(\d+)?\s*(?:mph|m/s|km/h)",
                                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                            
                            if (!windMatch.Success)
                            {
                                windMatch = System.Text.RegularExpressions.Regex.Match(
                                    period.DetailedForecast,
                                    @"(\w+(?:\s+\w+)?)\s+winds?\s+(?:up\s+to|around|about)?\s*(\d+)\s*(?:mph|m/s|km/h)",
                                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                            }
                            
                            if (windMatch.Success)
                            {
                                var direction = windMatch.Groups[1].Value;
                                if (int.TryParse(windMatch.Groups[2].Value, out var speed))
                                {
                                    wind = new WindInfo
                                    {
                                        Direction = direction,
                                        Speed = speed,
                                        SpeedUnit = "mph"
                                    };
                                    
                                    // Check for gusts
                                    var gustMatch = System.Text.RegularExpressions.Regex.Match(
                                        period.DetailedForecast,
                                        @"gusts?\s+to\s+(?:around|about)?\s*(\d+)\s*(?:mph|m/s|km/h)",
                                        System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                                    
                                    if (gustMatch.Success && int.TryParse(gustMatch.Groups[1].Value, out var gust))
                                    {
                                        wind.Gust = gust;
                                    }
                                }
                            }
                            
                            if (string.IsNullOrEmpty(condition))
                                condition = period.DetailedForecast;
                            if (string.IsNullOrEmpty(detailedForecast))
                                detailedForecast = period.DetailedForecast;
                        }
                    }
                    
                    response.DailyForecasts.Add(new DailyForecastDetail
                    {
                        Date = dayGroup.Key,
                        DayName = dayGroup.Key.ToString("ddd"),
                        HighTemperature = highTemp,
                        LowTemperature = lowTemp,
                        TemperatureUnit = "F",
                        PrecipitationChance = precipChance,
                        PrecipitationAmount = precipAmount?.Value,
                        PrecipitationUnit = precipAmount?.UnitCode,
                        RelativeHumidity = humidity,
                        UvIndex = uvIndex?.Value != null ? (int?)Math.Round(uvIndex.Value.Value) : null,
                        UvIndexDescription = uvIndex?.Value != null ? GetUvIndexDescription(uvIndex.Value.Value) : null,
                        Wind = wind,
                        Condition = condition,
                        DetailedForecast = detailedForecast,
                        Sunrise = response.AstronomicalData?.Sunrise,
                        Sunset = response.AstronomicalData?.Sunset
                    });
                }
            }
            
            // Current conditions already set from parameter if available
            
            // Add hourly forecasts if we have them
            if (hourlyForecast?.Properties?.Periods != null)
            {
                foreach (var period in hourlyForecast.Properties.Periods.Take(48))
                {
                    DateTime? startTime = null;
                    DateTime? endTime = null;
                    try
                    {
                        if (!string.IsNullOrEmpty(period.StartTime))
                            startTime = DateTime.Parse(period.StartTime);
                        if (!string.IsNullOrEmpty(period.EndTime))
                            endTime = DateTime.Parse(period.EndTime);
                    }
                    catch { }
                    
                    if (startTime.HasValue)
                    {
                        var hourlyPrecipChance = GetPrecipitationChanceForTime(gridpointData, startTime.Value)
                            ?? period.ProbabilityOfPrecipitation;
                        
                        var dewpointF = period.Dewpoint.HasValue
                            ? (int)Math.Round(CelsiusToFahrenheit(period.Dewpoint.Value))
                            : (int?)null;
                        
                        response.HourlyForecasts.Add(new HourlyForecastDetail
                        {
                            StartTime = startTime.Value,
                            EndTime = endTime ?? startTime.Value.AddHours(1),
                            Temperature = period.Temperature,
                            TemperatureUnit = period.TemperatureUnit,
                            Dewpoint = dewpointF,
                            RelativeHumidity = period.RelativeHumidity,
                            PrecipitationChance = hourlyPrecipChance,
                            Wind = new WindInfo
                            {
                                Speed = ExtractWindSpeedValue(period.WindSpeed),
                                SpeedUnit = "mph",
                                Direction = period.WindDirection,
                                Gust = ExtractWindSpeedValue(period.WindGust)
                            },
                            Condition = period.ShortForecast,
                            ShortForecast = period.ShortForecast,
                            Icon = period.Icon,
                            IsDaytime = period.IsDaytime
                        });
                    }
                }
            }
            
            return response;
        }

        private int? GetMaxTemperatureForDate(NwsGridpointResponse? gridpointData, DateTime date)
        {
            if (gridpointData?.Properties?.AdditionalProperties == null) return null;
            
            if (gridpointData.Properties.AdditionalProperties.TryGetValue("maxTemperature", out var maxTempElement))
            {
                try
                {
                    var layer = JsonSerializer.Deserialize<NwsGridpointQuantitativeLayer>(
                        maxTempElement.GetRawText(),
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                    
                    if (layer?.Values != null)
                    {
                        bool isCelsius = layer.Uom?.Contains("degC") == true;
                        var dayValues = layer.Values
                            .Where(v => !string.IsNullOrEmpty(v.ValidTime) && 
                                   DateTime.TryParse(v.ValidTime.Split('/')[0], out var validTime) &&
                                   validTime.Date == date)
                            .Where(v => v.Value.HasValue)
                            .Select(v => isCelsius
                                ? (int)Math.Round(CelsiusToFahrenheit(v.Value!.Value))
                                : (int)Math.Round(v.Value!.Value))
                            .ToList();
                        
                        return dayValues.Any() ? dayValues.Max() : null;
                    }
                }
                catch { }
            }
            
            return null;
        }

        private int? GetMinTemperatureForDate(NwsGridpointResponse? gridpointData, DateTime date)
        {
            if (gridpointData?.Properties?.AdditionalProperties == null) return null;
            
            if (gridpointData.Properties.AdditionalProperties.TryGetValue("minTemperature", out var minTempElement))
            {
                try
                {
                    var layer = JsonSerializer.Deserialize<NwsGridpointQuantitativeLayer>(
                        minTempElement.GetRawText(),
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                    
                    if (layer?.Values != null)
                    {
                        bool isCelsius = layer.Uom?.Contains("degC") == true;
                        var dayValues = layer.Values
                            .Where(v => !string.IsNullOrEmpty(v.ValidTime) && 
                                   DateTime.TryParse(v.ValidTime.Split('/')[0], out var validTime) &&
                                   validTime.Date == date)
                            .Where(v => v.Value.HasValue)
                            .Select(v => isCelsius
                                ? (int)Math.Round(CelsiusToFahrenheit(v.Value!.Value))
                                : (int)Math.Round(v.Value!.Value))
                            .ToList();
                        
                        return dayValues.Any() ? dayValues.Min() : null;
                    }
                }
                catch { }
            }
            
            return null;
        }

        private QuantitativeValue? GetPrecipitationForDate(NwsGridpointResponse? gridpointData, DateTime date)
        {
            if (gridpointData?.Properties?.AdditionalProperties == null) return null;
            
            if (gridpointData.Properties.AdditionalProperties.TryGetValue("quantitativePrecipitation", out var precipElement))
            {
                try
                {
                    var layer = JsonSerializer.Deserialize<NwsGridpointQuantitativeLayer>(
                        precipElement.GetRawText(),
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                    
                    if (layer?.Values != null)
                    {
                        bool isMm = layer.Uom?.Contains("mm") == true || layer.Uom?.Contains("kg/m2") == true;
                        var dayTotal = layer.Values
                            .Where(v => !string.IsNullOrEmpty(v.ValidTime) && 
                                   DateTime.TryParse(v.ValidTime.Split('/')[0], out var validTime) &&
                                   validTime.Date == date)
                            .Where(v => v.Value.HasValue)
                            .Sum(v => v.Value!.Value);
                        
                        if (dayTotal > 0)
                        {
                            return new QuantitativeValue
                            {
                                Value = isMm ? Math.Round(dayTotal / 25.4, 2) : dayTotal,
                                UnitCode = isMm ? "in" : layer.Uom
                            };
                        }
                    }
                }
                catch { }
            }
            
            return null;
        }

        private double? ExtractWindSpeedValue(string? windSpeed)
        {
            if (string.IsNullOrEmpty(windSpeed)) return null;
            
            // Extract numeric value from strings like "5 mph" or "10 to 15 mph"
            var match = System.Text.RegularExpressions.Regex.Match(windSpeed, @"(\d+(?:\.\d+)?)");
            if (match.Success && double.TryParse(match.Groups[1].Value, out var value))
            {
                return value;
            }
            
            return null;
        }

        private async Task<CurrentConditions?> GetCurrentConditionsFromStationsAsync(string observationStationsUrl)
        {
            try
            {
                // Get list of stations
                var stationsResponse = await _httpClient.GetAsync(observationStationsUrl);
                if (!stationsResponse.IsSuccessStatusCode)
                    return null;
                
                var stationsJson = await stationsResponse.Content.ReadAsStringAsync();
                using var stationsDoc = JsonDocument.Parse(stationsJson);
                var stationsRoot = stationsDoc.RootElement;
                
                // Extract station URLs from the response
                var stationUrls = new List<string>();
                if (stationsRoot.TryGetProperty("features", out var features))
                {
                    foreach (var feature in features.EnumerateArray())
                    {
                        if (feature.TryGetProperty("properties", out var props) &&
                            props.TryGetProperty("@id", out var stationId))
                        {
                            var stationIdValue = stationId.GetString();
                            if (!string.IsNullOrEmpty(stationIdValue))
                            {
                                stationUrls.Add(stationIdValue);
                            }
                        }
                    }
                }
                
                // Try to get latest observation from first available station
                foreach (var stationUrl in stationUrls.Take(3)) // Try up to 3 stations
                {
                    try
                    {
                        var latestUrl = $"{stationUrl}/observations/latest";
                        var obsResponse = await _httpClient.GetAsync(latestUrl);
                        if (obsResponse.IsSuccessStatusCode)
                        {
                            var obsJson = await obsResponse.Content.ReadAsStringAsync();
                            using var obsDoc = JsonDocument.Parse(obsJson);
                            var obsRoot = obsDoc.RootElement;
                            
                            if (obsRoot.TryGetProperty("properties", out var obsProps))
                            {
                                var observation = JsonSerializer.Deserialize<NwsObservationProperties>(
                                    obsProps.GetRawText(),
                                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                                
                                if (observation != null)
                                {
                                    var tempF = observation.Temperature.HasValue
                                        ? Math.Round(CelsiusToFahrenheit(observation.Temperature.Value), 1)
                                        : (double?)null;
                                    var dewpointF = observation.Dewpoint.HasValue
                                        ? Math.Round(CelsiusToFahrenheit(observation.Dewpoint.Value), 1)
                                        : (double?)null;

                                    double? apparentTempF = null;
                                    if (observation.WindChill.HasValue)
                                        apparentTempF = Math.Round(CelsiusToFahrenheit(observation.WindChill.Value), 1);
                                    else if (observation.HeatIndex.HasValue)
                                        apparentTempF = Math.Round(CelsiusToFahrenheit(observation.HeatIndex.Value), 1);

                                    var windSpeedMph = observation.WindSpeed.HasValue
                                        ? Math.Round(KmhToMph(observation.WindSpeed.Value), 1)
                                        : (double?)null;
                                    var windGustMph = observation.WindGust.HasValue
                                        ? Math.Round(KmhToMph(observation.WindGust.Value), 1)
                                        : (double?)null;

                                    var pressureMb = observation.BarometricPressure.HasValue
                                        ? Math.Round(PascalsToMillibars(observation.BarometricPressure.Value), 1)
                                        : (double?)null;

                                    var visibilityMiles = observation.Visibility.HasValue
                                        ? Math.Round(MetersToMiles(observation.Visibility.Value), 1)
                                        : (double?)null;

                                    return new CurrentConditions
                                    {
                                        Temperature = tempF,
                                        Dewpoint = dewpointF,
                                        ApparentTemperature = apparentTempF,
                                        RelativeHumidity = observation.RelativeHumidity,
                                        TemperatureUnit = "F",
                                        Wind = new WindInfo
                                        {
                                            Speed = windSpeedMph,
                                            SpeedUnit = "mph",
                                            Direction = observation.WindDirection?.ToString(),
                                            Gust = windGustMph
                                        },
                                        Pressure = pressureMb,
                                        PressureUnit = "mb",
                                        Visibility = visibilityMiles,
                                        VisibilityUnit = "mi",
                                        Condition = observation.TextDescription,
                                        Icon = observation.Icon
                                    };
                                }
                            }
                        }
                    }
                    catch
                    {
                        // Try next station
                        continue;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error getting current conditions from observation stations");
            }
            
            return null;
        }

        private int? GetRelativeHumidityForDate(NwsGridpointResponse? gridpointData, DateTime date)
        {
            if (gridpointData?.Properties?.AdditionalProperties == null) return null;
            
            if (gridpointData.Properties.AdditionalProperties.TryGetValue("relativeHumidity", out var humidityElement))
            {
                try
                {
                    var layer = JsonSerializer.Deserialize<NwsGridpointQuantitativeLayer>(
                        humidityElement.GetRawText(),
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                    
                    if (layer?.Values != null)
                    {
                        var dayValues = layer.Values
                            .Where(v => !string.IsNullOrEmpty(v.ValidTime) && 
                                   DateTime.TryParse(v.ValidTime.Split('/')[0], out var validTime) &&
                                   validTime.Date == date)
                            .Where(v => v.Value.HasValue)
                            .Select(v => (int)Math.Round(v.Value!.Value))
                            .ToList();
                        
                        return dayValues.Any() ? (int)dayValues.Average() : null;
                    }
                }
                catch { }
            }
            
            return null;
        }

        private QuantitativeValue? GetUvIndexForDate(NwsGridpointResponse? gridpointData, DateTime date)
        {
            if (gridpointData?.Properties?.AdditionalProperties == null) return null;
            
            // Note: UV index might be in a different property name, checking common ones
            var uvPropertyNames = new[] { "uvIndex", "uvindex", "ultravioletIndex" };
            
            foreach (var propName in uvPropertyNames)
            {
                if (gridpointData.Properties.AdditionalProperties.TryGetValue(propName, out var uvElement))
                {
                    try
                    {
                        var layer = JsonSerializer.Deserialize<NwsGridpointQuantitativeLayer>(
                            uvElement.GetRawText(),
                            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                        
                        if (layer?.Values != null)
                        {
                            var dayValues = layer.Values
                                .Where(v => !string.IsNullOrEmpty(v.ValidTime) && 
                                       DateTime.TryParse(v.ValidTime.Split('/')[0], out var validTime) &&
                                       validTime.Date == date)
                                .Where(v => v.Value.HasValue)
                                .Select(v => v.Value!.Value)
                                .ToList();
                            
                            if (dayValues.Any())
                            {
                                return new QuantitativeValue
                                {
                                    Value = dayValues.Max(), // Use max UV index for the day
                                    UnitCode = layer.Uom
                                };
                            }
                        }
                    }
                    catch { }
                }
            }
            
            return null;
        }

        private string GetUvIndexDescription(double uvIndex)
        {
            if (uvIndex < 3) return "Low";
            if (uvIndex < 6) return "Moderate";
            if (uvIndex < 8) return "High";
            if (uvIndex < 11) return "Very High";
            return "Extreme";
        }

        private int? GetPrecipitationChanceForDate(NwsGridpointResponse? gridpointData, DateTime date)
        {
            if (gridpointData?.Properties?.AdditionalProperties == null) return null;
            
            if (gridpointData.Properties.AdditionalProperties.TryGetValue("probabilityOfPrecipitation", out var precipElement))
            {
                try
                {
                    var layer = JsonSerializer.Deserialize<NwsGridpointQuantitativeLayer>(
                        precipElement.GetRawText(),
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                    
                    if (layer?.Values != null)
                    {
                        // Get max precipitation chance for the day
                        var dayValues = layer.Values
                            .Where(v => !string.IsNullOrEmpty(v.ValidTime) && 
                                   DateTime.TryParse(v.ValidTime.Split('/')[0], out var validTime) &&
                                   validTime.Date == date)
                            .Where(v => v.Value.HasValue)
                            .Select(v => (int)Math.Round(v.Value!.Value))
                            .ToList();
                        
                        return dayValues.Any() ? dayValues.Max() : null;
                    }
                }
                catch { }
            }
            
            return null;
        }

        private void BuildDailyForecastsFromGridpointData(
            ComprehensiveForecastResponse response,
            NwsGridpointResponse gridpointData,
            NwsPointProperties? pointProperties)
        {
            if (gridpointData?.Properties?.AdditionalProperties == null) return;
            
            // Get max and min temperature layers
            var maxTempLayer = GetTemperatureLayer(gridpointData, "maxTemperature");
            var minTempLayer = GetTemperatureLayer(gridpointData, "minTemperature");
            
            // Build forecasts for next 10 days
            for (int day = 0; day < 10; day++)
            {
                var date = DateTime.Today.AddDays(day);
                var maxTemp = GetTemperatureForDate(maxTempLayer, date, isMax: true);
                var minTemp = GetTemperatureForDate(minTempLayer, date, isMax: false);
                var humidity = GetRelativeHumidityForDate(gridpointData, date);
                var uvIndex = GetUvIndexForDate(gridpointData, date);
                var precipAmount = GetPrecipitationForDate(gridpointData, date);
                var precipChance = GetPrecipitationChanceForDate(gridpointData, date);
                
                response.DailyForecasts.Add(new DailyForecastDetail
                {
                    Date = date,
                    DayName = date.ToString("ddd"),
                    HighTemperature = maxTemp,
                    LowTemperature = minTemp,
                    TemperatureUnit = "F",
                    PrecipitationChance = precipChance,
                    PrecipitationAmount = precipAmount?.Value,
                    PrecipitationUnit = precipAmount?.UnitCode,
                    RelativeHumidity = humidity,
                    UvIndex = uvIndex?.Value != null ? (int?)Math.Round(uvIndex.Value.Value) : null,
                    UvIndexDescription = uvIndex?.Value != null ? GetUvIndexDescription(uvIndex.Value.Value) : null,
                    Sunrise = response.AstronomicalData?.Sunrise,
                    Sunset = response.AstronomicalData?.Sunset
                });
            }
        }
        
        private NwsGridpointQuantitativeLayer? GetTemperatureLayer(NwsGridpointResponse gridpointData, string layerName)
        {
            if (gridpointData.Properties.AdditionalProperties.TryGetValue(layerName, out var layerElement))
            {
                try
                {
                    return JsonSerializer.Deserialize<NwsGridpointQuantitativeLayer>(
                        layerElement.GetRawText(),
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                }
                catch { }
            }
            return null;
        }
        
        private int? GetTemperatureForDate(NwsGridpointQuantitativeLayer? layer, DateTime date, bool isMax)
        {
            if (layer?.Values == null) return null;
            
            bool isCelsius = layer.Uom?.Contains("degC") == true;
            var dayValues = layer.Values
                .Where(v => !string.IsNullOrEmpty(v.ValidTime) &&
                       DateTime.TryParse(v.ValidTime.Split('/')[0], out var validTime) &&
                       validTime.Date == date)
                .Where(v => v.Value.HasValue)
                .Select(v => isCelsius
                    ? (int)Math.Round(CelsiusToFahrenheit(v.Value!.Value))
                    : (int)Math.Round(v.Value!.Value))
                .ToList();
            
            return dayValues.Any() ? (isMax ? dayValues.Max() : dayValues.Min()) : null;
        }

        private int? GetPrecipitationChanceForTime(NwsGridpointResponse? gridpointData, DateTime time)
        {
            if (gridpointData?.Properties?.AdditionalProperties == null) return null;
            
            if (gridpointData.Properties.AdditionalProperties.TryGetValue("probabilityOfPrecipitation", out var precipElement))
            {
                try
                {
                    var layer = JsonSerializer.Deserialize<NwsGridpointQuantitativeLayer>(
                        precipElement.GetRawText(),
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                    
                    if (layer?.Values != null)
                    {
                        // Find the value that covers this time
                        foreach (var value in layer.Values)
                        {
                            if (!string.IsNullOrEmpty(value.ValidTime) && value.Value.HasValue)
                            {
                                // ValidTime is an ISO8601 interval like "2024-01-01T12:00:00+00:00/PT1H"
                                var parts = value.ValidTime.Split('/');
                                if (parts.Length >= 1 && DateTime.TryParse(parts[0], out var startTime))
                                {
                                    // Check if time falls within this interval (assuming 1 hour intervals)
                                    if (time >= startTime && time < startTime.AddHours(1))
                                    {
                                        return (int)Math.Round(value.Value.Value);
                                    }
                                }
                            }
                        }
                    }
                }
                catch { }
            }
            
            return null;
        }
        #region Unit Conversion Helpers

        private static double CelsiusToFahrenheit(double celsius) => celsius * 9.0 / 5.0 + 32.0;

        private static double KmhToMph(double kmh) => kmh * 0.621371;

        private static double PascalsToMillibars(double pascals) => pascals / 100.0;

        private static double MetersToMiles(double meters) => meters / 1609.344;

        #endregion
    }
}

