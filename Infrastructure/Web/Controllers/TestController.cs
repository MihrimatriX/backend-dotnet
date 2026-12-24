using EcommerceBackend.Application.Common;
using EcommerceBackend.Application.Options;
using Microsoft.AspNetCore.Mvc;

namespace EcommerceBackend.Infrastructure.Web.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class TestController : ControllerBase
    {
        private const string ServiceName = "ecommerce-backend-dotnet";
        private const string BackendId = "dotnet";

        private readonly IHostEnvironment _env;

        public TestController(IHostEnvironment env)
        {
            _env = env;
        }

        [HttpGet("hello")]
        public ActionResult<object> Hello()
        {
            if (IsBlockedInProduction())
                return ProductionForbidden();

            return Ok(new
            {
                message = "Hello from .NET Core!",
                status = "success",
                timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                framework = $".NET {Environment.Version.ToString(2)}",
                version = "1.0.0",
                backend = BackendId
            });
        }

        [HttpGet("health")]
        public ActionResult<object> Health()
        {
            if (IsBlockedInProduction())
                return ProductionForbidden();

            return Ok(new
            {
                status = "UP",
                service = ServiceName,
                timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                environment = _env.EnvironmentName,
                backend = BackendId
            });
        }

        [HttpGet("info")]
        public ActionResult<object> Info()
        {
            if (IsBlockedInProduction())
                return ProductionForbidden();

            return Ok(new
            {
                service = ServiceName,
                version = "1.0.0",
                framework = $".NET {Environment.Version.ToString(2)}",
                environment = _env.EnvironmentName,
                timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                uptime = Environment.TickCount64,
                machine = Environment.MachineName,
                os = Environment.OSVersion.ToString(),
                backend = BackendId
            });
        }

        [HttpGet("ping")]
        public ActionResult<object> Ping()
        {
            if (IsBlockedInProduction())
                return ProductionForbidden();

            return Ok(new { message = "pong", timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() });
        }

        private bool IsBlockedInProduction() =>
            _env.IsProduction() && !User.IsInRole(UserRoles.Admin);

        private ActionResult ProductionForbidden() =>
            StatusCode(StatusCodes.Status403Forbidden, new
            {
                success = false,
                message = ErrorMessages.Forbidden,
                errorCode = ErrorCodes.Forbidden
            });
    }
}
