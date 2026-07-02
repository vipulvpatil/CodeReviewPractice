// ============================================================================
// RateLimiter — Code Review Exercise
//
// This is a small ASP.NET Core Web API that implements per-client rate
// limiting. Please review the code below and note any issues you find —
// anything that looks off. No need to run it; a read-through review
// is fine.
// ============================================================================

using Microsoft.AspNetCore.Mvc;
using RateLimiter.Middleware;
using RateLimiter.Models;
using RateLimiter.Services;

// ---------------------------------------------------------------------------
// Program.cs — application startup
// ---------------------------------------------------------------------------

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var rule = new RateLimitRule
{
    MaxRequests = builder.Configuration.GetValue<int>("RateLimiting:MaxRequests", 10),
    WindowSeconds = builder.Configuration.GetValue<int>("RateLimiting:WindowSeconds", 60)
};
builder.Services.AddSingleton(rule);
builder.Services.AddSingleton<IRateLimiterService, RateLimiterService>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseMiddleware<RateLimitingMiddleware>();

app.UseAuthorization();
app.MapControllers();

app.Run();

// ---------------------------------------------------------------------------
// Models/RateLimitRule.cs
// ---------------------------------------------------------------------------

namespace RateLimiter.Models
{
    public class RateLimitRule
    {
        public int MaxRequests { get; set; } = 10;
        public int WindowSeconds { get; set; } = 60;
    }
}

// ---------------------------------------------------------------------------
// Services/IRateLimiterService.cs + Services/RateLimiterService.cs
// ---------------------------------------------------------------------------

namespace RateLimiter.Services
{
    public interface IRateLimiterService
    {
        bool ChekRateLimit(string clientKey);
        int GetCurentCount(string clientKey);
        void ResetClient(string clientKey);
        Dictionary<string, List<DateTime>> GetAllClients();
    }

    // Keeps track of how many requests each client has made recently
    // and decides whether new requests should be allowed through.
    public class RateLimiterService : IRateLimiterService
    {
        private Dictionary<string, List<DateTime>> _requestLog = new Dictionary<string, List<DateTime>>();

        private readonly int _maxRequests;
        private readonly TimeSpan _windowSize;

        public RateLimiterService(RateLimitRule rule)
        {
            _maxRequests = rule.MaxRequests;
            _windowSize = TimeSpan.FromSeconds(rule.WindowSeconds);
        }

        public bool ChekRateLimit(string clientKey)
        {
            var currnetTime = DateTime.Now;

            if (!_requestLog.ContainsKey(clientKey))
            {
                _requestLog[clientKey] = new List<DateTime>();
            }

            var timestamps = _requestLog[clientKey];

            // Rebuild the list every call by copying over everything that's
            // still inside the window.
            var validTimestamps = new List<DateTime>();
            foreach (var t in timestamps)
            {
                if (currnetTime - t < _windowSize)
                {
                    validTimestamps.Add(t);
                }
            }

            if (validTimestamps.Count >= _maxRequests)
            {
                // limitt exceeded, reject the request
                _requestLog[clientKey] = validTimestamps;
                return false;
            }

            validTimestamps.Add(currnetTime);
            _requestLog[clientKey] = validTimestamps;

            return true;
        }

        public int GetCurentCount(string clientKey)
        {
            if (_requestLog.ContainsKey(clientKey))
            {
                return _requestLog[clientKey].Count;
            }

            return 0;
        }

        public void ResetClient(string clientKey)
        {
            _requestLog.Remove(clientKey);
        }

        public Dictionary<string, List<DateTime>> GetAllClients()
        {
            return _requestLog;
        }
    }
}

// ---------------------------------------------------------------------------
// Middleware/RateLimitingMiddleware.cs
// ---------------------------------------------------------------------------

namespace RateLimiter.Middleware
{
    public class RateLimitingMiddleware
    {
        private readonly RequestDelegate _next;

        public RateLimitingMiddleware(RequestDelegate next)
        {
            _next = next;
        }

        public async Task InvokeAsync(HttpContext context, IRateLimiterService rateLimiter)
        {
            // Identify the client so we know whose bucket to check.
            // Falls back to the socket address if the client didn't send one.
            var clientKey = context.Request.Headers["X-Forwarded-For"].FirstOrDefault()
                ?? context.Connection.RemoteIpAddress?.ToString()
                ?? "unknown";

            if (!rateLimiter.ChekRateLimit(clientKey))
            {
                context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                await context.Response.WriteAsync("Rate limit exceeded. Please try again later.");
                return;
            }

            await _next(context);
        }
    }
}

// ---------------------------------------------------------------------------
// Controllers/DataController.cs + Controllers/AdminController.cs
// ---------------------------------------------------------------------------

namespace RateLimiter.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class DataController : ControllerBase
    {
        [HttpGet]
        public IActionResult Get()
        {
            return Ok(new { message = "Here is your data", timestamp = DateTime.Now });
        }
    }

    [ApiController]
    [Route("admin/[controller]")]
    public class AdminController : ControllerBase
    {
        private readonly IRateLimiterService _rateLimiter;

        public AdminController(IRateLimiterService rateLimiter)
        {
            _rateLimiter = rateLimiter;
        }

        [HttpGet("status")]
        public IActionResult GetStatus()
        {
            var clients = _rateLimiter.GetAllClients();
            return Ok(clients);
        }

        [HttpPost("reset/{clientKey}")]
        public IActionResult Reset(string clientKey)
        {
            _rateLimiter.ResetClient(clientKey);
            return Ok($"Reset limitt for client: {clientKey}");
        }
    }
}
