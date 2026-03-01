using CamAmWeatherService.Models;

namespace CamAmWeatherService.Services
{
    public interface INwsApiService
    {
        Task<List<ZoneInfo>> GetZonesByStateAsync(string state);
        
        Task<ComprehensiveForecastResponse> GetComprehensiveForecastByZoneAsync(string zoneId);
        Task<ComprehensiveForecastResponse> GetComprehensiveForecastByCoordinatesAsync(double latitude, double longitude);
    }
}

