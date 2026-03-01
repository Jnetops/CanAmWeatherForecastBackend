using System.Text.Json;
using System.Text.Json.Serialization;

namespace CamAmWeatherService.Models
{
    public class NwsZone
    {
        public string? Id { get; set; }
        public string? Type { get; set; }
        public string? Name { get; set; }
        public string? State { get; set; }
        public NwsZoneProperties? Properties { get; set; }
    }

    public class NwsZoneProperties
    {
        [JsonPropertyName("@id")]
        public string? AtId { get; set; }
        
        [JsonPropertyName("@type")]
        public string? AtType { get; set; }
        
        public string? Id { get; set; }
        public string? Type { get; set; }
        public string? Name { get; set; }
        public string? State { get; set; }
        public string? EffectiveDate { get; set; }
        public string? ExpirationDate { get; set; }
        public string? ForecastOffice { get; set; }
        public string? GridIdentifier { get; set; }
        public string? AwipsLocationIdentifier { get; set; }
        
        // Cwa can be a string or array
        [JsonPropertyName("cwa")]
        [JsonConverter(typeof(StringOrArrayConverter))]
        public string? Cwa { get; set; }
        
        // ForecastOffices is an array
        [JsonPropertyName("forecastOffices")]
        [JsonConverter(typeof(StringOrArrayConverter))]
        public string? ForecastOffices { get; set; }
        
        // TimeZone is an array
        [JsonPropertyName("timeZone")]
        [JsonConverter(typeof(StringOrArrayConverter))]
        public string? TimeZone { get; set; }
        
        // ObservationStations is an array
        [JsonPropertyName("observationStations")]
        [JsonConverter(typeof(StringOrArrayConverter))]
        public string? ObservationStations { get; set; }
        
        public string? RadarStation { get; set; }
    }

    // Custom converter to handle properties that can be either string or array
    public class StringOrArrayConverter : JsonConverter<string?>
    {
        public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String)
            {
                return reader.GetString();
            }
            else if (reader.TokenType == JsonTokenType.StartArray)
            {
                // Read the array and get the first element
                if (reader.Read() && reader.TokenType == JsonTokenType.String)
                {
                    var value = reader.GetString();
                    // Skip the rest of the array
                    while (reader.Read() && reader.TokenType != JsonTokenType.EndArray) { }
                    return value;
                }
                // If first element is not a string, skip the entire array
                while (reader.Read() && reader.TokenType != JsonTokenType.EndArray) { }
                return null;
            }
            else if (reader.TokenType == JsonTokenType.Null)
            {
                return null;
            }
            
            // Skip unknown token types
            if (reader.TokenType != JsonTokenType.None)
            {
                reader.Skip();
            }
            return null;
        }

        public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options)
        {
            if (value == null)
                writer.WriteNullValue();
            else
                writer.WriteStringValue(value);
        }
    }

    public class NwsZoneResponse
    {
        public List<NwsZone>? Features { get; set; }
    }
}

