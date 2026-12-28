// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Resilience.AspNetCore.Extensions;
using EricksonLopez.Resilience.AspNetCore.Filters;
using EricksonLopez.Resilience.AspNetCore.HealthChecks;
using EricksonLopez.Resilience.AspNetCore.Metadata;
using EricksonLopez.Resilience.AspNetCore.Middleware;
using EricksonLopez.Resilience.DependencyInjection;
using EricksonLopez.Resilience.Extensions;
using EricksonLopez.Resilience.Options;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Xunit;

namespace EricksonLopez.Resilience.AspNetCore.Tests;

public sealed class AuditHttpAndMiddlewareRegressionTests
{
    private sealed class TrackingHttpResponseMessage : HttpResponseMessage
    {
        public bool WasDisposed { get; private set; }

        public TrackingHttpResponseMessage(HttpStatusCode statusCode)
            : base(statusCode)
        {
        }

        protected override void Dispose(bool disposing)
        {
            WasDisposed = true;
            base.Dispose(disposing);
        }
    }

    private sealed class SequenceHttpHandler : HttpMessageHandler
    {
        private readonly Queue<Func<HttpResponseMessage>> _responses;
        public int Calls { get; private set; }

        public SequenceHttpHandler(IEnumerable<Func<HttpResponseMessage>> responses)
        {
            _responses = new Queue<Func<HttpResponseMessage>>(responses);
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(_responses.Dequeue()());
        }
    }

    private sealed class StartedResponseFeature : IHttpResponseFeature
    {
        public int StatusCode { get; set; } = 200;
        public string? ReasonPhrase { get; set; }
        public IHeaderDictionary Headers { get; set; } = new HeaderDictionary();
        public Stream Body { get; set; } = new MemoryStream();
        public bool HasStarted { get; set; }
        public void OnStarting(Func<object, Task> callback, object state) { }
        public void OnCompleted(Func<object, Task> callback, object state) { }
    }

    [Fact]
    public async Task Inv20_AddStandardResilienceHandler_Retries503And429_AndDisposesIntermediateResponses()
    {
        var r503 = new TrackingHttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        var r429 = new TrackingHttpResponseMessage(HttpStatusCode.TooManyRequests);
        var r200 = new TrackingHttpResponseMessage(HttpStatusCode.OK);

        var sequenceHandler = new SequenceHttpHandler(new Func<HttpResponseMessage>[]
        {
            () => r503,
            () => r429,
            () => r200
        });

        var services = new ServiceCollection();
        services.AddEricksonLopezResilience();
        services.AddHttpClient("ResilientApi")
            .AddStandardResilienceHandler("fast-http-policy", builder =>
            {
                foreach (var s in builder.Strategies)
                {
                    if (s is RetryStrategyOptions r)
                    {
                        r.Delay = TimeSpan.Zero;
                    }
                }
            })
            .ConfigurePrimaryHttpMessageHandler(() => sequenceHandler);

        await using var sp = services.BuildServiceProvider();
        var client = sp.GetRequiredService<IHttpClientFactory>().CreateClient("ResilientApi");

        using var finalResponse = await client.GetAsync("https://example.test/orders");

        finalResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        sequenceHandler.Calls.Should().Be(3);
        r503.WasDisposed.Should().BeTrue();
        r429.WasDisposed.Should().BeTrue();
    }

    [Fact]
    public async Task Inv19_ResilienceMiddleware_DoesNotRetryAfterResponseHasStarted_AndCleansReentrancyKey()
    {
        var services = new ServiceCollection();
        services.AddEricksonLopezResilience(opt =>
        {
            opt.AddPolicy("inbound-retry", b => b.AddRetry(r =>
            {
                r.MaxRetryAttempts = 3;
                r.Delay = TimeSpan.Zero;
            }));
        });

        await using var sp = services.BuildServiceProvider();
        var executor = sp.GetRequiredService<IResilienceExecutor>();

        var responseFeature = new StartedResponseFeature();
        var httpContext = new DefaultHttpContext();
        httpContext.Features.Set<IHttpResponseFeature>(responseFeature);
        httpContext.SetEndpoint(new Endpoint(
            _ => Task.CompletedTask,
            new EndpointMetadataCollection(new ResilienceEndpointMetadata("inbound-retry")),
            "StreamingEndpoint"));

        var downstreamInvocations = 0;
        var middleware = new ResilienceMiddleware(_ =>
        {
            downstreamInvocations++;
            responseFeature.HasStarted = true;
            throw new IOException("Mid-stream reset after headers sent");
        });

        var act = async () => await middleware.InvokeAsync(httpContext, executor);
        await act.Should().ThrowAsync<IOException>();

        // Must NOT re-execute _next once Response.HasStarted is true!
        downstreamInvocations.Should().Be(1);
        httpContext.Items.ContainsKey(ResilienceEndpointFilter.ReentrancyKeyPrefix + "inbound-retry").Should().BeFalse();
    }

    [Fact]
    public async Task HealthCheck_HonorsRegistrationFailureStatus_AndContainsAccessorExceptions()
    {
        var check = new ResilienceCircuitBreakerHealthCheck("payments-cb", () => CircuitBreakerState.Open);
        var context = new HealthCheckContext
        {
            Registration = new HealthCheckRegistration("cb", check, failureStatus: HealthStatus.Degraded, tags: null)
        };

        var result = await check.CheckHealthAsync(context);
        result.Status.Should().Be(HealthStatus.Degraded);

        var throwingCheck = new ResilienceCircuitBreakerHealthCheck("broken-accessor", () => throw new InvalidOperationException("Boom"));
        var throwingContext = new HealthCheckContext
        {
            Registration = new HealthCheckRegistration("cb-throw", throwingCheck, failureStatus: HealthStatus.Degraded, tags: null)
        };

        var throwingResult = await throwingCheck.CheckHealthAsync(throwingContext);
        throwingResult.Status.Should().Be(HealthStatus.Degraded);
        throwingResult.Exception.Should().BeOfType<InvalidOperationException>();
    }

    [Fact]
    public async Task RequireResilience_OnRouteHandlerAndRouteGroup_AndDelegatingHandlerUnbufferedAndOptionsBranches_WorkCleanly()
    {
        var webBuilder = Microsoft.AspNetCore.Builder.WebApplication.CreateSlimBuilder();
        webBuilder.Services.AddEricksonLopezResilience(opt =>
        {
            opt.AddPolicy("route-pol", b => b.AddTimeout(TimeSpan.FromSeconds(5)));
        });

        await using var app = webBuilder.Build();
        app.UseResilience();
        var routeHandler = app.MapGet("/items/{id:int}", (int id) => Results.Ok(id))
            .RequireResilience("route-pol");
        routeHandler.Should().NotBeNull();

        var group = app.MapGroup("/v1").RequireResilience("route-pol");
        group.Should().NotBeNull();

        Action nullMiddleware = () => _ = new ResilienceMiddleware(null!);
        nullMiddleware.Should().Throw<ArgumentNullException>();

        IHealthChecksBuilder? nullHcBuilder = null;
        Action nullHcAct = () => nullHcBuilder!.AddCircuitBreakerCheck("hc", "pol", () => CircuitBreakerState.Closed);
        nullHcAct.Should().Throw<ArgumentNullException>();

        var executor = app.Services.GetRequiredService<IResilienceExecutor>();
        var customOpts = new Http.ResilienceDelegatingHandlerOptions
        {
            BufferRequestContent = false,
            MaxBufferSize = 2048
        };

        using var unbufferedHandler = new Http.ResilienceDelegatingHandler(executor, "route-pol", customOpts)
        {
            InnerHandler = new SequenceHttpHandler(new Func<HttpResponseMessage>[]
            {
                () => new HttpResponseMessage(HttpStatusCode.OK)
            })
        };
        unbufferedHandler.Options.Should().BeSameAs(customOpts);

        using var client = new HttpClient(unbufferedHandler);
        using var resp = await client.PostAsync("https://example.test/unbuffered", new StringContent("payload"));
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
