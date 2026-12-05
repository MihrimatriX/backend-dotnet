using System.Diagnostics;
using EcommerceBackend.Infrastructure.Logging;
using EcommerceBackend.Infrastructure.Web.Controllers;

namespace EcommerceBackend.Infrastructure.Middleware;

/// <summary>
/// HTTP isteklerini süre, durum kodu, metrik ve korelasyon ile yapılandırılmış loglar.
/// Yanıt gövdesini bellekte tamponlamaz ve istemci IP'si için <c>ForwardedHeadersMiddleware</c> sonucunu kullanır.
/// </summary>
public sealed class RequestLoggingMiddleware
{
    private const int SlowRequestThresholdMs = 1500;
    private readonly RequestDelegate _next;
    private readonly ILogger<RequestLoggingMiddleware> _logger;

    public RequestLoggingMiddleware(RequestDelegate next, ILogger<RequestLoggingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path.Value ?? string.Empty;
        var correlationId = context.Items[CorrelationIdConstants.HttpContextItemKey] as string ?? "-";
        var request = context.Request;
        var stopwatch = Stopwatch.StartNew();

        MetricsController.IncrementActiveConnections();
        try
        {
            await _next(context);
        }
        finally
        {
            MetricsController.DecrementActiveConnections();
            stopwatch.Stop();

            var elapsed = stopwatch.ElapsedMilliseconds;
            var status = context.Response.StatusCode;
            var clientIp = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

            if (!IsOperationalPath(path))
            {
                var routePattern = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? path;
                MetricsController.IncrementHttpRequests(request.Method, routePattern, status.ToString());
                MetricsController.RecordHttpRequestDuration(request.Method, routePattern, stopwatch.Elapsed.TotalSeconds);
            }

            using (_logger.BeginScope(new Dictionary<string, object?>
            {
                ["CorrelationId"] = correlationId,
                ["Method"] = request.Method,
                ["Path"] = path,
                ["StatusCode"] = status,
                ["ElapsedMs"] = elapsed,
                ["ClientIp"] = clientIp,
            }))
            {
                if (IsOperationalPath(path))
                {
                    _logger.LogDebug(
                        "HTTP {StatusCode} {Method} {Path} ({ElapsedMs} ms)",
                        status,
                        request.Method,
                        path,
                        elapsed);
                }
                else if (elapsed >= SlowRequestThresholdMs)
                {
                    _logger.LogWarning(
                        "Yavaş istek: {Method} {Path} → {StatusCode} ({ElapsedMs} ms)",
                        request.Method,
                        path,
                        status,
                        elapsed);
                }
                else if (status >= 500)
                {
                    _logger.LogError(
                        "HTTP {StatusCode} {Method} {Path} ({ElapsedMs} ms)",
                        status,
                        request.Method,
                        path,
                        elapsed);
                }
                else if (status >= 400)
                {
                    _logger.LogWarning(
                        "HTTP {StatusCode} {Method} {Path} ({ElapsedMs} ms)",
                        status,
                        request.Method,
                        path,
                        elapsed);
                }
                else
                {
                    _logger.LogInformation(
                        "HTTP {StatusCode} {Method} {Path} ({ElapsedMs} ms)",
                        status,
                        request.Method,
                        path,
                        elapsed);
                }
            }
        }
    }

    private static bool IsOperationalPath(string path) =>
        path.StartsWith("/api/health", StringComparison.OrdinalIgnoreCase)
        || path.Equals("/health", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith("/actuator", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith("/api/metrics", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith("/metrics", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith("/swagger", StringComparison.OrdinalIgnoreCase);
}
