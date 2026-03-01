using System.Text.Json.Serialization;

namespace CamAmWeatherService.Models
{
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum ForecastRequestType
    {
        Zone,
        Coordinates
    }

    public class ComprehensiveForecastRequest
    {
        public ForecastRequestType RequestType { get; set; }
        public string? ZoneId { get; set; }
        public double? Latitude { get; set; }
        public double? Longitude { get; set; }
    }

    /// <summary>
    /// Comprehensive forecast response with 10-day forecast and detailed metrics
    /// </summary>
    public class ComprehensiveForecastResponse
    {
        public string? Location { get; set; }
        public string? Updated { get; set; }
        public CurrentConditions? CurrentConditions { get; set; }
        public List<DailyForecastDetail>? DailyForecasts { get; set; }
        public List<HourlyForecastDetail>? HourlyForecasts { get; set; }
        public AstronomicalData? AstronomicalData { get; set; }
    }

    public class CurrentConditions
    {
        public double? Temperature { get; set; }
        public double? Dewpoint { get; set; }
        public double? ApparentTemperature { get; set; }
        public int? RelativeHumidity { get; set; }
        public string? TemperatureUnit { get; set; }
        public string? Condition { get; set; }
        public string? Icon { get; set; }
        public WindInfo? Wind { get; set; }
        public double? Pressure { get; set; }
        public string? PressureUnit { get; set; }
        public double? Visibility { get; set; }
        public string? VisibilityUnit { get; set; }
    }

    public class DailyForecastDetail
    {
        public DateTime Date { get; set; }
        public string? DayName { get; set; }
        public int? HighTemperature { get; set; }
        public int? LowTemperature { get; set; }
        public string? TemperatureUnit { get; set; }
        public int? PrecipitationChance { get; set; }
        public double? PrecipitationAmount { get; set; }
        public string? PrecipitationUnit { get; set; }
        public WindInfo? Wind { get; set; }
        public string? Condition { get; set; }
        public string? ShortForecast { get; set; }
        public string? DetailedForecast { get; set; }
        public string? Icon { get; set; }
        public int? RelativeHumidity { get; set; }
        public int? UvIndex { get; set; }
        public string? UvIndexDescription { get; set; }
        public DateTime? Sunrise { get; set; }
        public DateTime? Sunset { get; set; }
    }

    public class HourlyForecastDetail
    {
        public DateTime StartTime { get; set; }
        public DateTime EndTime { get; set; }
        public int Temperature { get; set; }
        public string? TemperatureUnit { get; set; }
        public int? Dewpoint { get; set; }
        public int? RelativeHumidity { get; set; }
        public int? PrecipitationChance { get; set; }
        public double? PrecipitationAmount { get; set; }
        public string? PrecipitationUnit { get; set; }
        public WindInfo? Wind { get; set; }
        public string? Condition { get; set; }
        public string? ShortForecast { get; set; }
        public string? Icon { get; set; }
        public bool IsDaytime { get; set; }
        public double? SkyCover { get; set; }
    }

    public class WindInfo
    {
        public double? Speed { get; set; }
        public string? SpeedUnit { get; set; }
        public string? Direction { get; set; }
        public double? Gust { get; set; }
    }

    public class AstronomicalData
    {
        public DateTime? Sunrise { get; set; }
        public DateTime? Sunset { get; set; }
        public DateTime? CivilTwilightBegin { get; set; }
        public DateTime? CivilTwilightEnd { get; set; }
    }
}

