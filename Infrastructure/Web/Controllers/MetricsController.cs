using EcommerceBackend.Application.Common;
using EcommerceBackend.Application.Options;
using EcommerceBackend.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Prometheus;

namespace EcommerceBackend.Infrastructure.Web.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class MetricsController : ControllerBase
    {
        private readonly ApplicationDbContext _context;
        private readonly IHostEnvironment _env;
        private readonly ILogger<MetricsController> _logger;

        // Custom Prometheus metrics
        private static readonly Counter HttpRequestsTotal = Metrics
            .CreateCounter("http_requests_total", "Total HTTP requests", new[] { "method", "endpoint", "status" });

        private static readonly Histogram HttpRequestDuration = Metrics
            .CreateHistogram("http_request_duration_seconds", "HTTP request duration", new[] { "method", "endpoint" });

        private static readonly Gauge ActiveConnections = Metrics
            .CreateGauge("active_connections", "Number of active connections");

        private static readonly Counter OrdersTotal = Metrics
            .CreateCounter("orders_total", "Total orders", new[] { "status" });

        private static readonly Gauge ProductsInStock = Metrics
            .CreateGauge("products_in_stock", "Number of products in stock");

        private static long _totalHttpRequestsCount;
        private static long _activeConnectionsCount;

        public MetricsController(
            ApplicationDbContext context,
            IHostEnvironment env,
            ILogger<MetricsController> logger)
        {
            _context = context;
            _env = env;
            _logger = logger;
        }

        [HttpGet]
        public async Task<ActionResult<string>> GetMetrics(CancellationToken ct)
        {
            if (IsUnauthorizedInProduction())
                return ProductionForbidden();

            try
            {
                await RefreshDatabaseGaugesAsync(ct);
                using var stream = new MemoryStream();
                await Metrics.DefaultRegistry.CollectAndExportAsTextAsync(stream, ct);
                stream.Position = 0;
                var metrics = new StreamReader(stream).ReadToEnd();
                return Content(metrics, "text/plain; version=0.0.4; charset=utf-8");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting metrics");
                return StatusCode(500, "Error retrieving metrics");
            }
        }

        [HttpGet("prometheus")]
        public Task<ActionResult<string>> GetPrometheusMetrics(CancellationToken ct) =>
            GetMetrics(ct);

        /// <summary>
        /// Özel metrik özeti (§4.16): HTTP sayaçları canlı süreçten, sipariş/ürün sayıları veritabanından okunur.
        /// </summary>
        [HttpGet("custom")]
        public async Task<ActionResult<object>> GetCustomMetrics(CancellationToken ct)
        {
            if (IsUnauthorizedInProduction())
                return ProductionForbidden();

            try
            {
                var (totalOrders, productsInStock) = await RefreshDatabaseGaugesAsync(ct);

                var customMetrics = new
                {
                    httpRequests = new
                    {
                        total = Interlocked.Read(ref _totalHttpRequestsCount),
                        description = "Total HTTP requests"
                    },
                    httpRequestDuration = new
                    {
                        description = "HTTP request duration histogram"
                    },
                    activeConnections = new
                    {
                        value = Interlocked.Read(ref _activeConnectionsCount),
                        description = "Number of active connections"
                    },
                    orders = new
                    {
                        total = totalOrders,
                        description = "Total orders"
                    },
                    products = new
                    {
                        inStock = productsInStock,
                        description = "Number of products in stock"
                    },
                    timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
                };

                return Ok(customMetrics);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting custom metrics");
                return StatusCode(500, "Error retrieving custom metrics");
            }
        }

        private async Task<(int TotalOrders, int ProductsInStock)> RefreshDatabaseGaugesAsync(CancellationToken ct)
        {
            var totalOrders = await _context.Orders.AsNoTracking().CountAsync(o => o.IsActive, ct);
            var inStock = await _context.Products.AsNoTracking().CountAsync(p => p.IsActive && p.UnitInStock > 0, ct);
            ProductsInStock.Set(inStock);
            return (totalOrders, inStock);
        }

        private bool IsUnauthorizedInProduction() =>
            _env.IsProduction() && !User.IsInRole(UserRoles.Admin);

        private ActionResult ProductionForbidden() =>
            StatusCode(StatusCodes.Status403Forbidden, new
            {
                success = false,
                message = ErrorMessages.Forbidden,
                errorCode = ErrorCodes.Forbidden
            });

        // Helper methods to update metrics
        public static void IncrementHttpRequests(string method, string endpoint, string status)
        {
            Interlocked.Increment(ref _totalHttpRequestsCount);
            HttpRequestsTotal.WithLabels(method, endpoint, status).Inc();
        }

        public static void RecordHttpRequestDuration(string method, string endpoint, double duration)
        {
            HttpRequestDuration.WithLabels(method, endpoint).Observe(duration);
        }

        public static void IncrementActiveConnections()
        {
            var current = Interlocked.Increment(ref _activeConnectionsCount);
            ActiveConnections.Set(current);
        }

        public static void DecrementActiveConnections()
        {
            var current = Math.Max(0, Interlocked.Decrement(ref _activeConnectionsCount));
            ActiveConnections.Set(current);
        }

        public static void SetActiveConnections(double count)
        {
            ActiveConnections.Set(count);
        }

        public static void IncrementOrders(string status)
        {
            OrdersTotal.WithLabels(status).Inc();
        }

        public static void SetProductsInStock(double count)
        {
            ProductsInStock.Set(count);
        }
    }
}