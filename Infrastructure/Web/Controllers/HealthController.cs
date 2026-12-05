using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace EcommerceBackend.Infrastructure.Web.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class HealthController : ControllerBase
    {
        private readonly HealthCheckService _healthCheckService;
        private readonly IHostEnvironment _env;
        private readonly ILogger<HealthController> _logger;

        public HealthController(
            HealthCheckService healthCheckService,
            IHostEnvironment env,
            ILogger<HealthController> logger)
        {
            _healthCheckService = healthCheckService;
            _env = env;
            _logger = logger;
        }

        [HttpGet]
        public async Task<ActionResult<object>> GetHealth(CancellationToken ct)
        {
            try
            {
                var healthReport = await _healthCheckService.CheckHealthAsync(ct);

                var response = new
                {
                    status = healthReport.Status.ToString(),
                    totalDuration = healthReport.TotalDuration.TotalMilliseconds,
                    entries = healthReport.Entries.Select(entry => new
                    {
                        name = entry.Key,
                        status = entry.Value.Status.ToString(),
                        duration = entry.Value.Duration.TotalMilliseconds,
                        description = entry.Value.Description,
                        data = entry.Value.Data,
                        exception = _env.IsProduction() ? null : entry.Value.Exception?.Message
                    }).ToArray(),
                    timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
                };

                var statusCode = healthReport.Status == HealthStatus.Unhealthy ? 503 : 200;
                return StatusCode(statusCode, response);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error checking health");
                return StatusCode(500, new
                {
                    status = "Unhealthy",
                    error = _env.IsProduction() ? "Health check failed." : ex.Message,
                    timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
                });
            }
        }

        /// <summary>
        /// Hazırlık yoklaması: <c>ready</c> etiketli bağımlılıkları (veritabanı, RabbitMQ, Redis) kontrol eder.
        /// Redis isteğe bağlı olduğundan Degraded hâlâ Ready kabul edilir; veritabanı/RabbitMQ erişilemezse 503 döner.
        /// </summary>
        [HttpGet("ready")]
        public async Task<ActionResult<object>> GetReadiness(CancellationToken ct)
        {
            var report = await _healthCheckService.CheckHealthAsync(r => r.Tags.Contains("ready"), ct);
            var isReady = report.Status != HealthStatus.Unhealthy;

            return StatusCode(
                isReady ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable,
                new
                {
                    status = isReady ? "Ready" : "NotReady",
                    healthStatus = report.Status.ToString(),
                    timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
                });
        }

        [HttpGet("live")]
        public ActionResult<object> GetLiveness()
        {
            return Ok(new
            {
                status = "Alive",
                timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
            });
        }
    }
}
