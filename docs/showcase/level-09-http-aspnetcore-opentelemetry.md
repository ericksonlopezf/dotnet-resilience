# Level 09: Satellite Packages — ASP.NET Core, HttpClient & OpenTelemetry

## 1. Resilient `HttpClient` Integration (`Level9Extensions.cs`)
Attach resilience policies and bounded buffering options (`ResilienceDelegatingHandlerOptions`) via `AddResiliencePolicy` or `AddStandardResilienceHandler`:

```csharp
using System;
using System.Net.Http;
using EricksonLopez.Resilience.AspNetCore.Extensions;
using EricksonLopez.Resilience.AspNetCore.Http;
using EricksonLopez.Resilience.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddEricksonLopezResilience();

services.AddHttpClient("WeatherApi", client => client.BaseAddress = new Uri("https://api.weather.example.com/"))
    .AddResiliencePolicy("http-weather-service", options =>
    {
        options.MaxBufferSize = ResilienceDelegatingHandlerOptions.DefaultMaxBufferSize;
        options.BufferRequestContent = true;
    });

services.AddHttpClient("PaymentGatewayApi", client => client.BaseAddress = new Uri("https://api.payments.example.com/"))
    .AddStandardResilienceHandler("http-standard-payments", builder =>
        builder.AddTimeout(TimeSpan.FromSeconds(15)));
```

---

## 2. Minimal API Endpoint Metadata & `ResilienceEndpointFilter`
Protect Minimal API routes with `RequireResilience(...)` and `ResilienceEndpointFilter`:

```csharp
using System.Threading.Tasks;
using EricksonLopez.Resilience.AspNetCore.Extensions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

RequestDelegate healthDelegate = static ctx =>
{
    ctx.Response.StatusCode = StatusCodes.Status200OK;
    return Task.CompletedTask;
};
app.MapGet("/health/resilient", healthDelegate).RequireResilience("minimal-endpoint-policy");
```

---

## 3. OpenTelemetry Metrics, Cardinality Bounds & Sanitized Tracing
`Level9Extensions` exercises:
- `OpenTelemetryResilienceExtensions.WithTelemetry()` on `RetryStrategyOptions`, `CircuitBreakerStrategyOptions`, and `TimeoutStrategyOptions`.
- `ResilienceMeter.RecordExecution`, `RecordRetry`, `RecordCircuitStateChange`, `RecordTimeout`, `RecordRateLimitRejection`, `IncludeTenantIdTag`, `IncludeOperationNameTag`, `MaxOperationNameLength`.
- `ResilienceActivitySource.StartExecutionActivity`, `ExceptionSanitizer`, `EnrichWithPayload`, `AttachRequestPayload`, `AttachResponsePayload`, and `RecordException`.
