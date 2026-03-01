using Microsoft.AspNetCore.Mvc;
using CamAmWeatherService.Models;
using CamAmWeatherService.Services;

namespace CamAmWeatherService.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class NwsWeatherController : ControllerBase
    {
        private readonly INwsApiService _nwsApiService;
        private readonly ILogger<NwsWeatherController> _logger;

        public NwsWeatherController(INwsApiService nwsApiService, ILogger<NwsWeatherController> logger)
        {
            _nwsApiService = nwsApiService;
            _logger = logger;
        }

        /// <summary>
        /// Get zones and weather stations for a specific state
        /// </summary>
        /// <param name="state">Two-letter state abbreviation (e.g., CO, CA, NY)</param>
        /// <returns>List of zones and weather stations</returns>
        [HttpGet("zones/{state}")]
        [ProducesResponseType(typeof(List<ZoneInfo>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<List<ZoneInfo>>> GetZonesByState(string state)
        {
            if (string.IsNullOrWhiteSpace(state) || state.Length != 2)
            {
                return BadRequest("State must be a two-letter abbreviation (e.g., CO, CA, NY)");
            }

            try
            {
                var zones = await _nwsApiService.GetZonesByStateAsync(state.ToUpper());
                return Ok(zones);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving zones for state {State}", state);
                return StatusCode(500, $"Error retrieving zones: {ex.Message}");
            }
        }

        /// <summary>
        /// Get comprehensive 10-day forecast by zone ID or coordinates
        /// </summary>
        /// <param name="request">Request specifying requestType ("Zone" or "Coordinates") and the relevant parameters</param>
        /// <returns>Comprehensive forecast with 10-day daily forecast, hourly data, astronomical data, and detailed metrics</returns>
        [HttpPost("forecast/comprehensive")]
        [ProducesResponseType(typeof(ComprehensiveForecastResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<ComprehensiveForecastResponse>> GetComprehensiveForecast(
            [FromBody] ComprehensiveForecastRequest request)
        {
            try
            {
                ComprehensiveForecastResponse forecast;

                switch (request.RequestType)
                {
                    case ForecastRequestType.Zone:
                        if (string.IsNullOrWhiteSpace(request.ZoneId))
                            return BadRequest("ZoneId is required when requestType is 'Zone'");

                        forecast = await _nwsApiService.GetComprehensiveForecastByZoneAsync(request.ZoneId);
                        break;

                    case ForecastRequestType.Coordinates:
                        if (!request.Latitude.HasValue || !request.Longitude.HasValue)
                            return BadRequest("Latitude and Longitude are required when requestType is 'Coordinates'");

                        if (request.Latitude < -90 || request.Latitude > 90)
                            return BadRequest("Latitude must be between -90 and 90");

                        if (request.Longitude < -180 || request.Longitude > 180)
                            return BadRequest("Longitude must be between -180 and 180");

                        forecast = await _nwsApiService.GetComprehensiveForecastByCoordinatesAsync(
                            request.Latitude.Value, request.Longitude.Value);
                        break;

                    default:
                        return BadRequest("Invalid requestType. Must be 'Zone' or 'Coordinates'");
                }

                return Ok(forecast);
            }
            catch (HttpRequestException ex)
            {
                _logger.LogError(ex, "Error retrieving comprehensive forecast for request {@Request}", request);
                return NotFound("Forecast not available for the specified location");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving comprehensive forecast for request {@Request}", request);
                return StatusCode(500, $"Error retrieving forecast: {ex.Message}");
            }
        }
    }
}

