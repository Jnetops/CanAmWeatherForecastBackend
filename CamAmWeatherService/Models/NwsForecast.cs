namespace CamAmWeatherService.Models
{
    // Zone forecast response (used for /zones/{type}/{zoneId}/forecast)
    public class NwsZoneForecastResponse
    {
        public NwsZoneForecastProperties? Properties { get; set; }
    }

    public class NwsZoneForecastProperties
    {
        public string? Zone { get; set; }
        public string? Updated { get; set; }
        public NwsZoneForecastPeriod[]? Periods { get; set; }
    }

    public class NwsZoneForecastPeriod
    {
        public int Number { get; set; }
        public string? Name { get; set; }
        public string? DetailedForecast { get; set; }
    }

    public class NwsHourlyForecastResponse
    {
        public NwsHourlyForecastProperties? Properties { get; set; }
    }

    public class NwsHourlyForecastProperties
    {
        public string? Updated { get; set; }
        public string? Units { get; set; }
        public string? ForecastGenerator { get; set; }
        public string? GeneratedAt { get; set; }
        public string? UpdateTime { get; set; }
        public string? ValidTimes { get; set; }
        public NwsHourlyForecastPeriod[]? Periods { get; set; }
    }

    public class NwsHourlyForecastPeriod
    {
        public int Number { get; set; }
        public string? Name { get; set; }
        public string? StartTime { get; set; }
        public string? EndTime { get; set; }
        public bool IsDaytime { get; set; }
        public int Temperature { get; set; }
        public string? TemperatureUnit { get; set; }
        public string? WindSpeed { get; set; }
        public string? WindGust { get; set; }
        public string? WindDirection { get; set; }
        public string? Icon { get; set; }
        public string? ShortForecast { get; set; }
        public string? DetailedForecast { get; set; }
        
        [System.Text.Json.Serialization.JsonConverter(typeof(QuantitativeValueConverter))]
        public int? Dewpoint { get; set; }
        
        [System.Text.Json.Serialization.JsonConverter(typeof(QuantitativeValueConverter))]
        public int? RelativeHumidity { get; set; }
        
        [System.Text.Json.Serialization.JsonConverter(typeof(QuantitativeValueConverter))]
        public int? ProbabilityOfPrecipitation { get; set; }
    }

    // Custom converter to handle QuantitativeValue objects (which have a "value" property) or direct numbers
    public class QuantitativeValueConverter : System.Text.Json.Serialization.JsonConverter<int?>
    {
        public override int? Read(ref System.Text.Json.Utf8JsonReader reader, Type typeToConvert, System.Text.Json.JsonSerializerOptions options)
        {
            if (reader.TokenType == System.Text.Json.JsonTokenType.Number)
            {
                if (reader.TryGetInt32(out var intValue))
                {
                    return intValue;
                }
                // If it's a decimal/double, convert to int
                if (reader.TryGetDouble(out var doubleValue))
                {
                    return (int)Math.Round(doubleValue);
                }
                return null;
            }
            else if (reader.TokenType == System.Text.Json.JsonTokenType.StartObject)
            {
                // It's a QuantitativeValue object, read through it to find the "value" property
                int? result = null;
                string? currentProperty = null;
                
                while (reader.Read())
                {
                    if (reader.TokenType == System.Text.Json.JsonTokenType.PropertyName)
                    {
                        currentProperty = reader.GetString();
                    }
                    else if (reader.TokenType == System.Text.Json.JsonTokenType.Number && currentProperty == "value")
                    {
                        if (reader.TryGetInt32(out var intValue))
                        {
                            result = intValue;
                        }
                        else if (reader.TryGetDouble(out var doubleValue))
                        {
                            result = (int)Math.Round(doubleValue);
                        }
                    }
                    else if (reader.TokenType == System.Text.Json.JsonTokenType.Null && currentProperty == "value")
                    {
                        result = null;
                    }
                    else if (reader.TokenType == System.Text.Json.JsonTokenType.EndObject)
                    {
                        break;
                    }
                    else
                    {
                        // Skip other properties or values
                        if (reader.TokenType == System.Text.Json.JsonTokenType.StartObject || 
                            reader.TokenType == System.Text.Json.JsonTokenType.StartArray)
                        {
                            reader.Skip();
                        }
                    }
                }
                
                return result;
            }
            else if (reader.TokenType == System.Text.Json.JsonTokenType.Null)
            {
                return null;
            }
            
            // Skip unknown token types
            if (reader.TokenType != System.Text.Json.JsonTokenType.None)
            {
                reader.Skip();
            }
            return null;
        }

        public override void Write(System.Text.Json.Utf8JsonWriter writer, int? value, System.Text.Json.JsonSerializerOptions options)
        {
            if (value == null)
                writer.WriteNullValue();
            else
                writer.WriteNumberValue(value.Value);
        }
    }

    public class NwsPointResponse
    {
        public NwsPointProperties? Properties { get; set; }
    }

    public class NwsPointProperties
    {
        public string? Cwa { get; set; }
        public string? ForecastOffice { get; set; }
        public int? GridX { get; set; }
        public int? GridY { get; set; }
        public string? GridId { get; set; }
        public string? Forecast { get; set; }
        public string? ForecastHourly { get; set; }
        public string? ForecastGridData { get; set; }
        public string? ObservationStations { get; set; }
        public NwsPointLocation? RelativeLocation { get; set; }
        public NwsAstronomicalData? AstronomicalData { get; set; }
        public string? TimeZone { get; set; }
    }

    public class NwsAstronomicalData
    {
        public string? Sunrise { get; set; }
        public string? Sunset { get; set; }
        public string? Transit { get; set; }
        public string? CivilTwilightBegin { get; set; }
        public string? CivilTwilightEnd { get; set; }
        public string? NauticalTwilightBegin { get; set; }
        public string? NauticalTwilightEnd { get; set; }
        public string? AstronomicalTwilightBegin { get; set; }
        public string? AstronomicalTwilightEnd { get; set; }
    }

    public class NwsPointLocation
    {
        public string? Type { get; set; }
        public NwsPointGeometry? Geometry { get; set; }
        public NwsPointLocationProperties? Properties { get; set; }
    }

    public class NwsPointGeometry
    {
        public string? Type { get; set; }
        public double[]? Coordinates { get; set; }
    }

    public class NwsPointLocationProperties
    {
        public string? City { get; set; }
        public string? State { get; set; }
        public NwsPointDistance? Distance { get; set; }
        public NwsPointBearing? Bearing { get; set; }
    }

    public class NwsPointDistance
    {
        public double? Value { get; set; }
        public string? UnitCode { get; set; }
    }

    public class NwsPointBearing
    {
        public double? Value { get; set; }
        public string? UnitCode { get; set; }
    }
}

