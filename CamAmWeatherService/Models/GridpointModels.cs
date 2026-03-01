using System.Text.Json;
using System.Text.Json.Serialization;

namespace CamAmWeatherService.Models
{
    // Gridpoint raw data response (GeoJSON Feature)
    public class NwsGridpointResponse
    {
        public NwsGridpointProperties? Properties { get; set; }
    }

    public class NwsGridpointProperties
    {
        public string? UpdateTime { get; set; }
        public string? ValidTimes { get; set; }
        public QuantitativeValue? Elevation { get; set; }
        public string? ForecastOffice { get; set; }
        public string? GridId { get; set; }
        public int? GridX { get; set; }
        public int? GridY { get; set; }
        
        // Raw data layers - these are dynamic properties in the JSON
        // We'll use JsonExtensionData to capture them
        [JsonExtensionData]
        public Dictionary<string, JsonElement>? AdditionalProperties { get; set; }
    }

    // Gridpoint forecast response (GeoJSON Feature)
    public class NwsGridpointForecastResponse
    {
        public NwsGridpointForecastProperties? Properties { get; set; }
    }

    public class NwsGridpointForecastProperties
    {
        public string? Updated { get; set; }
        public string? Units { get; set; }
        public string? ForecastGenerator { get; set; }
        public string? GeneratedAt { get; set; }
        public string? UpdateTime { get; set; }
        public string? ValidTimes { get; set; }
        public QuantitativeValue? Elevation { get; set; }
        public NwsGridpointForecastPeriod[]? Periods { get; set; }
    }

    public class NwsGridpointForecastPeriod
    {
        public int Number { get; set; }
        public string? Name { get; set; }
        public string? StartTime { get; set; }
        public string? EndTime { get; set; }
        public bool IsDaytime { get; set; }
        
        // Temperature can be int or QuantitativeValue
        [JsonConverter(typeof(QuantitativeValueIntConverter))]
        public int? Temperature { get; set; }
        
        public string? TemperatureUnit { get; set; }
        public string? TemperatureTrend { get; set; }
        
        // ProbabilityOfPrecipitation is QuantitativeValue
        [JsonConverter(typeof(QuantitativeValueIntConverter))]
        public int? ProbabilityOfPrecipitation { get; set; }
        
        [JsonConverter(typeof(WindSpeedConverter))]
        public string? WindSpeed { get; set; }
        
        [JsonConverter(typeof(QuantitativeValueDoubleConverter))]
        public double? WindSpeedValue { get; set; }
        
        [JsonConverter(typeof(WindSpeedConverter))]
        public string? WindGust { get; set; }
        
        [JsonConverter(typeof(QuantitativeValueDoubleConverter))]
        public double? WindGustValue { get; set; }
        
        public string? WindDirection { get; set; }
        public string? Icon { get; set; }
        public string? ShortForecast { get; set; }
        public string? DetailedForecast { get; set; }
        
        [JsonConverter(typeof(QuantitativeValueIntConverter))]
        public int? Dewpoint { get; set; }
        
        [JsonConverter(typeof(QuantitativeValueIntConverter))]
        public int? RelativeHumidity { get; set; }
    }

    // Quantitative value model
    public class QuantitativeValue
    {
        public double? Value { get; set; }
        public double? MaxValue { get; set; }
        public double? MinValue { get; set; }
        public string? UnitCode { get; set; }
        public string? QualityControl { get; set; }
    }

    // Gridpoint quantitative value layer (for raw data)
    public class NwsGridpointQuantitativeLayer
    {
        public string? Uom { get; set; }
        public NwsGridpointQuantitativeValue[]? Values { get; set; }
    }

    public class NwsGridpointQuantitativeValue
    {
        public string? ValidTime { get; set; }
        public double? Value { get; set; }
    }

    // Converter for wind speed (can be string or QuantitativeValue)
    public class WindSpeedConverter : JsonConverter<string?>
    {
        public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String)
            {
                return reader.GetString();
            }
            else if (reader.TokenType == JsonTokenType.StartObject)
            {
                // It's a QuantitativeValue object, extract the value
                using var doc = JsonDocument.ParseValue(ref reader);
                var root = doc.RootElement;
                
                if (root.TryGetProperty("value", out var valueElement))
                {
                    if (valueElement.ValueKind == JsonValueKind.Number)
                    {
                        var value = valueElement.GetDouble();
                        var unitCode = root.TryGetProperty("unitCode", out var unit) 
                            ? unit.GetString() 
                            : "wmoUnit:m_s-1";
                        
                        // Convert to readable format
                        return $"{value:F0} {GetWindSpeedUnit(unitCode)}";
                    }
                }
                return null;
            }
            else if (reader.TokenType == JsonTokenType.Null)
            {
                return null;
            }
            
            if (reader.TokenType != JsonTokenType.None)
            {
                reader.Skip();
            }
            return null;
        }

        private string GetWindSpeedUnit(string? unitCode)
        {
            if (string.IsNullOrEmpty(unitCode)) return "mph";
            if (unitCode.Contains("m_s-1") || unitCode.Contains("m.s-1")) return "m/s";
            if (unitCode.Contains("km_h-1") || unitCode.Contains("km.h-1")) return "km/h";
            return "mph";
        }

        public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options)
        {
            if (value == null)
                writer.WriteNullValue();
            else
                writer.WriteStringValue(value);
        }
    }

    // Converter for QuantitativeValue to int (used in forecast periods)
    public class QuantitativeValueIntConverter : JsonConverter<int?>
    {
        public override int? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Number)
            {
                if (reader.TryGetInt32(out var intValue))
                    return intValue;
                if (reader.TryGetDouble(out var doubleValue))
                    return (int)Math.Round(doubleValue);
                return null;
            }
            else if (reader.TokenType == JsonTokenType.StartObject)
            {
                int? result = null;
                string? currentProperty = null;
                
                while (reader.Read())
                {
                    if (reader.TokenType == JsonTokenType.PropertyName)
                        currentProperty = reader.GetString();
                    else if (reader.TokenType == JsonTokenType.Number && currentProperty == "value")
                    {
                        if (reader.TryGetInt32(out var intValue))
                            result = intValue;
                        else if (reader.TryGetDouble(out var doubleValue))
                            result = (int)Math.Round(doubleValue);
                    }
                    else if (reader.TokenType == JsonTokenType.Null && currentProperty == "value")
                        result = null;
                    else if (reader.TokenType == JsonTokenType.EndObject)
                        break;
                    else if (reader.TokenType == JsonTokenType.StartObject || reader.TokenType == JsonTokenType.StartArray)
                        reader.Skip();
                }
                
                return result;
            }
            else if (reader.TokenType == JsonTokenType.Null)
                return null;
            
            if (reader.TokenType != JsonTokenType.None)
                reader.Skip();
            return null;
        }

        public override void Write(Utf8JsonWriter writer, int? value, JsonSerializerOptions options)
        {
            if (value == null)
                writer.WriteNullValue();
            else
                writer.WriteNumberValue(value.Value);
        }
    }

    // Converter for QuantitativeValue to double
    public class QuantitativeValueDoubleConverter : JsonConverter<double?>
    {
        public override double? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Number)
            {
                if (reader.TryGetDouble(out var doubleValue))
                    return doubleValue;
                return null;
            }
            else if (reader.TokenType == JsonTokenType.StartObject)
            {
                double? result = null;
                string? currentProperty = null;
                
                while (reader.Read())
                {
                    if (reader.TokenType == JsonTokenType.PropertyName)
                        currentProperty = reader.GetString();
                    else if (reader.TokenType == JsonTokenType.Number && currentProperty == "value")
                    {
                        if (reader.TryGetDouble(out var doubleValue))
                            result = doubleValue;
                    }
                    else if (reader.TokenType == JsonTokenType.Null && currentProperty == "value")
                        result = null;
                    else if (reader.TokenType == JsonTokenType.EndObject)
                        break;
                    else if (reader.TokenType == JsonTokenType.StartObject || reader.TokenType == JsonTokenType.StartArray)
                        reader.Skip();
                }
                
                return result;
            }
            else if (reader.TokenType == JsonTokenType.Null)
                return null;
            
            if (reader.TokenType != JsonTokenType.None)
                reader.Skip();
            return null;
        }

        public override void Write(Utf8JsonWriter writer, double? value, JsonSerializerOptions options)
        {
            if (value == null)
                writer.WriteNullValue();
            else
                writer.WriteNumberValue(value.Value);
        }
    }
}

