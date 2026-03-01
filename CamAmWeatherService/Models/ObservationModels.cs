using System.Text.Json.Serialization;

namespace CamAmWeatherService.Models
{
    // Observation response (GeoJSON Feature)
    public class NwsObservationResponse
    {
        public NwsObservationProperties? Properties { get; set; }
    }

    public class NwsObservationProperties
    {
        [JsonPropertyName("@id")]
        public string? Id { get; set; }
        
        [JsonPropertyName("@type")]
        public string? Type { get; set; }
        
        public string? Station { get; set; }
        public string? Timestamp { get; set; }
        
        [JsonConverter(typeof(QuantitativeValueDoubleConverter))]
        public double? Temperature { get; set; }
        
        [JsonConverter(typeof(QuantitativeValueDoubleConverter))]
        public double? Dewpoint { get; set; }
        
        [JsonConverter(typeof(QuantitativeValueIntConverter))]
        public int? RelativeHumidity { get; set; }
        
        [JsonConverter(typeof(QuantitativeValueDoubleConverter))]
        public double? WindSpeed { get; set; }
        
        [JsonConverter(typeof(QuantitativeValueDoubleConverter))]
        public double? WindGust { get; set; }
        
        [JsonConverter(typeof(QuantitativeValueIntConverter))]
        public int? WindDirection { get; set; }
        
        [JsonConverter(typeof(QuantitativeValueDoubleConverter))]
        public double? BarometricPressure { get; set; }
        
        [JsonConverter(typeof(QuantitativeValueDoubleConverter))]
        public double? Visibility { get; set; }
        
        [JsonConverter(typeof(QuantitativeValueDoubleConverter))]
        public double? WindChill { get; set; }
        
        [JsonConverter(typeof(QuantitativeValueDoubleConverter))]
        public double? HeatIndex { get; set; }
        
        public string? TextDescription { get; set; }
        public string? Icon { get; set; }
    }

    // Observation station collection response
    public class NwsObservationStationCollection
    {
        public NwsObservationStationFeature[]? Features { get; set; }
    }

    public class NwsObservationStationFeature
    {
        public NwsObservationStationProperties? Properties { get; set; }
    }

    public class NwsObservationStationProperties
    {
        [JsonPropertyName("@id")]
        public string? Id { get; set; }
        
        [JsonPropertyName("@type")]
        public string? Type { get; set; }
        
        public string? StationIdentifier { get; set; }
        public string? Name { get; set; }
    }
}

