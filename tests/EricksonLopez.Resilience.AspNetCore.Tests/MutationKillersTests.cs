// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Resilience.AspNetCore.Extensions;
using EricksonLopez.Resilience.AspNetCore.Filters;
using EricksonLopez.Resilience.AspNetCore.HealthChecks;
using EricksonLopez.Resilience.AspNetCore.Http;
using EricksonLopez.Resilience.AspNetCore.Metadata;
using EricksonLopez.Resilience.AspNetCore.Middleware;
using EricksonLopez.Resilience.Builder;
using EricksonLopez.Resilience.DependencyInjection;
using EricksonLopez.Resilience.Options;
using EricksonLopez.Result;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Xunit;

namespace EricksonLopez.Resilience.AspNetCore.Tests;

public sealed class MutationKillersTests
{
    [Fact]
    public void ExtensionAndOptions_GuardClauses_And_TransientClassifierHelpers_ThrowAndClassifyExactBoundaries()
    {
        // AspNetCoreResilienceExtensions guards: pass null policyName too so null builder guard MUST fire before ResilienceEndpointMetadata!
        IEndpointConventionBuilder? nullConvention = null;
        RouteHandlerBuilder? nullRouteHandler = null;
        IApplicationBuilder? nullApp = null;
        ((Action)(() => nullConvention!.RequireResilience(null!))).Should().Throw<ArgumentNullException>().WithParameterName("builder");
        var capExecForRoutes = new CapturingAttemptExecutor();
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddSingleton<IResilienceExecutor>(capExecForRoutes);
        using var app = builder.Build();
        var group = app.MapGroup("/v1");
        ((Action)(() => group.RequireResilience(null!))).Should().Throw<ArgumentException>().WithParameterName("policyName");
        ((Action)(() => group.RequireResilience("   "))).Should().Throw<ArgumentException>().WithParameterName("policyName");

        var routeBuilder = app.MapGet("/ping", () => "pong");
        ((Action)(() => nullRouteHandler!.RequireResilience(null!))).Should().Throw<ArgumentNullException>().WithParameterName("builder");
        ((Action)(() => routeBuilder.RequireResilience(null!))).Should().Throw<ArgumentException>().WithParameterName("policyName");
        ((Action)(() => routeBuilder.RequireResilience("   "))).Should().Throw<ArgumentException>().WithParameterName("policyName");
        ((Action)(() => nullApp!.UseResilience())).Should().Throw<ArgumentNullException>().WithParameterName("app");

        // Verify RouteGroupBuilder & RouteHandlerBuilder actually attach metadata AND execute ResilienceEndpointFilter end-to-end!
        group.RequireResilience("group-policy");
        group.MapGet("/items", () => "ok");
        routeBuilder.RequireResilience("route-policy");

        var endpoints = ((IEndpointRouteBuilder)app).DataSources.SelectMany(ds => ds.Endpoints).ToList();
        var pingEp = endpoints.First(e => e.DisplayName != null && e.DisplayName.Contains("/ping"));
        pingEp.Metadata.GetMetadata<ResilienceEndpointMetadata>()!.PolicyName.Should().Be("route-policy");
        var pingHttp = new DefaultHttpContext { RequestServices = app.Services };
        pingHttp.Request.Method = "GET";
        pingHttp.Request.Path = "/ping";
        pingHttp.SetEndpoint(pingEp);
        pingEp.RequestDelegate!(pingHttp).GetAwaiter().GetResult();
        capExecForRoutes.LastOperationName.Should().Be("GET /ping");

        var itemsEp = endpoints.First(e => e.DisplayName != null && e.DisplayName.Contains("/v1/items"));
        itemsEp.Metadata.GetMetadata<ResilienceEndpointMetadata>()!.PolicyName.Should().Be("group-policy");
        var itemsHttp = new DefaultHttpContext { RequestServices = app.Services };
        itemsHttp.Request.Method = "GET";
        itemsHttp.Request.Path = "/v1/items";
        itemsHttp.SetEndpoint(itemsEp);
        itemsEp.RequestDelegate!(itemsHttp).GetAwaiter().GetResult();
        capExecForRoutes.LastOperationName.Should().Be("GET /v1/items");

        // CircuitBreakerHealthCheckExtensions guard (pass null name so builder null guard MUST fire first!)
        IHealthChecksBuilder? nullHcBuilder = null;
        ((Action)(() => nullHcBuilder!.AddCircuitBreakerCheck(null!, "p", () => CircuitBreakerState.Closed))).Should().Throw<ArgumentNullException>().WithParameterName("builder");

        // HttpClientResilienceExtensions guards (both 2-arg and 3-arg overloads with null policyName so builder null guard fires first!)
        IHttpClientBuilder? nullHttpBuilder = null;
        ((Action)(() => nullHttpBuilder!.AddResiliencePolicy(null!))).Should().Throw<ArgumentNullException>().WithParameterName("builder");
        ((Action)(() => nullHttpBuilder!.AddResiliencePolicy(null!, _ => { }))).Should().Throw<ArgumentNullException>().WithParameterName("builder");
        var services = new ServiceCollection();
        services.AddEricksonLopezResilience(o => o.AddPolicy("p", _ => { }));
        var hc = services.AddHttpClient("c");
        ((Action)(() => hc.AddResiliencePolicy(null!))).Should().Throw<ArgumentException>();
        ((Action)(() => hc.AddResiliencePolicy("  "))).Should().Throw<ArgumentException>();

        var configuredCalled = false;
        hc.AddResiliencePolicy("p", opt =>
        {
            configuredCalled = true;
            opt.MaxBufferSize = 1;
        });
        using var sp = services.BuildServiceProvider();
        _ = sp.GetRequiredService<IHttpClientFactory>().CreateClient("c");
        configuredCalled.Should().BeTrue();

        // ResilienceDelegatingHandlerOptions MaxBufferSize boundary: 0 is valid (non-negative), -1 throws with exact message!
        var dOpt = new ResilienceDelegatingHandlerOptions { MaxBufferSize = 0 };
        dOpt.MaxBufferSize.Should().Be(0);
        ((Action)(() => dOpt.MaxBufferSize = -1)).Should().Throw<ArgumentOutOfRangeException>()
            .Which.Message.Should().Contain("MaxBufferSize must be non-negative.");

        // Internal helper IsTransientHttpOrResultFailure on Result<int>
        HttpClientResilienceExtensions.IsTransientHttpOrResultFailure(Result<int>.Failure(Error.Unavailable("u", "down"))).Should().BeTrue();
        HttpClientResilienceExtensions.IsTransientHttpOrResultFailure(Result<int>.Failure(Error.Validation("v", "bad"))).Should().BeFalse();
    }

    [Fact]
    public async Task ResilienceCircuitBreakerHealthCheck_ThrowingAccessor_PopulatesPolicyDataAndDescription()
    {
        var hc = new ResilienceCircuitBreakerHealthCheck("payments-cb", () => throw new InvalidOperationException("probe-error"));
        var registration = new HealthCheckRegistration("cb", hc, HealthStatus.Degraded, null);
        var result = await hc.CheckHealthAsync(new HealthCheckContext { Registration = registration });

        result.Status.Should().Be(HealthStatus.Degraded);
        result.Description.Should().Be("Circuit breaker 'payments-cb' state evaluation failed.");
        result.Exception.Should().BeOfType<InvalidOperationException>();
        result.Data.Should().ContainKey("resilience.policy").WhoseValue.Should().Be("payments-cb");
    }

    [Fact]
    public async Task ResilienceDelegatingHandler_Guards_ExactMaxBufferBoundary_StreamExceptions_AndIntermediateDisposal()
    {
        var services = new ServiceCollection();
        services.AddEricksonLopezResilience(o =>
        {
            o.AddPolicy("retry-http", b => b.AddRetry(new RetryStrategyOptions
            {
                MaxRetryAttempts = 2,
                Delay = TimeSpan.Zero,
                ShouldHandleResult = r => r is HttpResponseMessage { StatusCode: HttpStatusCode.ServiceUnavailable }
            }));
        });
        await using var sp = services.BuildServiceProvider();
        var executor = sp.GetRequiredService<IResilienceExecutor>();

        // 1. Null request guard AND pre-canceled token guard (before buffering or executor!) on protected SendAsync
        var innerCalledOnPreCancel = false;
        using var guardHandler = new ResilienceDelegatingHandler(executor, "retry-http", new ResilienceDelegatingHandlerOptions { MaxBufferSize = 10 })
        {
            InnerHandler = new CallbackHttpHandler((_, _) =>
            {
                innerCalledOnPreCancel = true;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
            })
        };
        var sendMethod = typeof(ResilienceDelegatingHandler).GetMethod("SendAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;
        await ((Func<Task>)(() => (Task<HttpResponseMessage>)sendMethod.Invoke(guardHandler, new object?[] { null, CancellationToken.None })!))
            .Should().ThrowAsync<ArgumentNullException>();

        using var preCanceledCts = new CancellationTokenSource();
        preCanceledCts.Cancel();
        using var preCancelReq = new HttpRequestMessage(HttpMethod.Get, "https://api.test/precancel");
        var neverAllowExecHandler = new ResilienceDelegatingHandler(new ThrowingIfCalledExecutor(), "never", new ResilienceDelegatingHandlerOptions { BufferRequestContent = false })
        {
            InnerHandler = new CallbackHttpHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)))
        };
        await ((Func<Task>)(() => (Task<HttpResponseMessage>)sendMethod.Invoke(neverAllowExecHandler, new object?[] { preCancelReq, preCanceledCts.Token })!))
            .Should().ThrowAsync<OperationCanceledException>();
        innerCalledOnPreCancel.Should().BeFalse();

        // 2. Exact boundary on ContentLength pre-flight check (L53/L55):
        // Use DeclaredLengthHttpContent whose Headers.ContentLength is 10 vs 11 while body only writes 1 byte,
        // so ONLY the pre-flight ContentLength > MaxBufferSize check can reject 11 (and 10 MUST pass!).
        using var client = new HttpClient(guardHandler);
        using var exact10 = new DeclaredLengthHttpContent(declaredLength: 10, actualBytes: 1);
        using var okResp = await client.PostAsync("https://api.test/exact", exact10);
        okResp.StatusCode.Should().Be(HttpStatusCode.OK);

        using var over11 = new DeclaredLengthHttpContent(declaredLength: 11, actualBytes: 1);
        var ex11 = await ((Func<Task>)(() => client.PostAsync("https://api.test/over", over11)))
            .Should().ThrowAsync<InvalidOperationException>();
        ex11.Which.Message.Should().Contain("Request content length (11 bytes) exceeds the configured maximum buffer limit");

        // 3. Unmeasured stream throwing HttpRequestException("buffer limit") vs HttpRequestException("network reset") vs ArgumentOutOfRangeException
        using var unmeasuredOver = new UnmeasuredOversizedContent(new byte[64]);
        var exStream = await ((Func<Task>)(() => client.PostAsync("https://api.test/stream-over", unmeasuredOver)))
            .Should().ThrowAsync<InvalidOperationException>();
        exStream.Which.Message.Should().Contain("exceeds the configured maximum buffer limit").And.Contain("Increase ResilienceDelegatingHandlerOptions.MaxBufferSize");

        using var nonBufferHttpExContent = new CustomExceptionContent(new HttpRequestException("socket broken during read"));
        await ((Func<Task>)(() => client.PostAsync("https://api.test/net-err", nonBufferHttpExContent)))
            .Should().ThrowAsync<HttpRequestException>().WithMessage("socket broken during read");

        using var argOutExContent = new CustomExceptionContent(new ArgumentOutOfRangeException("len", "overflow"));
        var exArgOut = await ((Func<Task>)(() => client.PostAsync("https://api.test/arg-out", argOutExContent)))
            .Should().ThrowAsync<InvalidOperationException>();
        exArgOut.Which.Message.Should().Contain("exceeds the configured maximum buffer limit").And.Contain("Increase ResilienceDelegatingHandlerOptions.MaxBufferSize");

        // 4. Intermediate 503 response disposed on Retry #2 AND disposed in catch if Retry #2 throws!
        var r503A = new DisposableProbeResponse(HttpStatusCode.ServiceUnavailable);
        var r200A = new DisposableProbeResponse(HttpStatusCode.OK);
        using var handlerRetryOk = new ResilienceDelegatingHandler(executor, "retry-http")
        {
            InnerHandler = new CallbackHttpHandler((_, attempt) => Task.FromResult<HttpResponseMessage>(attempt == 1 ? r503A : r200A))
        };
        using var clientRetryOk = new HttpClient(handlerRetryOk);
        var finalResp = await clientRetryOk.GetAsync("https://api.test/retry-ok");
        r503A.Disposed.Should().BeTrue();
        r200A.Disposed.Should().BeFalse();
        finalResp.Dispose();

        // Using a mock executor that does NOT auto-dispose intermediate results so ONLY ResilienceDelegatingHandler's own disposal lines (L99 & L113) are tested!
        var rawRetryExecutor = new SimpleTwoAttemptExecutor();
        var r503B = new DisposableProbeResponse(HttpStatusCode.ServiceUnavailable);
        var r503C = new DisposableProbeResponse(HttpStatusCode.ServiceUnavailable);
        using var handlerRaw = new ResilienceDelegatingHandler(rawRetryExecutor, "raw")
        {
            InnerHandler = new CallbackHttpHandler((_, attempt) =>
                attempt == 1
                    ? Task.FromResult<HttpResponseMessage>(r503B)
                    : Task.FromException<HttpResponseMessage>(new HttpRequestException("fail-2")))
        };
        using var clientRaw = new HttpClient(handlerRaw);
        await ((Func<Task>)(() => clientRaw.GetAsync("https://api.test/raw-fail"))).Should().ThrowAsync<HttpRequestException>();
        r503B.Disposed.Should().BeTrue();

        var rawSuccessOn2Executor = new SimpleRetryResultExecutor();
        using var handlerRaw2 = new ResilienceDelegatingHandler(rawSuccessOn2Executor, "raw")
        {
            InnerHandler = new CallbackHttpHandler((_, attempt) =>
                Task.FromResult<HttpResponseMessage>(attempt == 1 ? r503C : new DisposableProbeResponse(HttpStatusCode.OK)))
        };
        using var clientRaw2 = new HttpClient(handlerRaw2);
        using var okRaw2 = await clientRaw2.GetAsync("https://api.test/raw-ok");
        r503C.Disposed.Should().BeTrue();

        // 5. Typed Fallback replacing failed 503 HttpResponseMessage with synthetic 200 OK MUST dispose the discarded 503 response!
        var r503Fb = new DisposableProbeResponse(HttpStatusCode.ServiceUnavailable);
        var r200Fb = new DisposableProbeResponse(HttpStatusCode.OK);
        var fbHttpServices = new ServiceCollection();
        fbHttpServices.AddEricksonLopezResilience(o =>
        {
            o.AddPipeline<HttpResponseMessage>("fb-http", b => b.AddFallback(new FallbackStrategyOptions<HttpResponseMessage>
            {
                ShouldHandleResult = r => r.StatusCode == HttpStatusCode.ServiceUnavailable,
                FallbackAction = _ => ValueTask.FromResult<HttpResponseMessage>(r200Fb)
            }));
        });
        await using var fbSp = fbHttpServices.BuildServiceProvider();
        using var handlerFb = new ResilienceDelegatingHandler(fbSp.GetRequiredService<IResilienceExecutor>(), "fb-http")
        {
            InnerHandler = new CallbackHttpHandler((_, _) => Task.FromResult<HttpResponseMessage>(r503Fb))
        };
        using var clientFb = new HttpClient(handlerFb);
        var returnedFb = await clientFb.GetAsync("https://api.test/fb");
        returnedFb.Should().BeSameAs(r200Fb);
        r503Fb.Disposed.Should().BeTrue();
        r200Fb.Disposed.Should().BeFalse();
        returnedFb.Dispose();
    }

    [Fact]
    public async Task Middleware_And_EndpointFilter_Guards_OperationNames_ReentrancyCleanup_AndHasStartedBoundaries()
    {
        var capExec = new CapturingAttemptExecutor();
        var services = new ServiceCollection();
        services.AddSingleton<IResilienceExecutor>(capExec);
        await using var sp = services.BuildServiceProvider();

        // 1. Null guards on Middleware & EndpointFilter (verify exact "context" paramName on Middleware!)
        var mwNoop = new ResilienceMiddleware(_ => Task.CompletedTask);
        (await ((Func<Task>)(() => mwNoop.InvokeAsync(null!, capExec))).Should().ThrowAsync<ArgumentNullException>()).WithParameterName("context");
        (await ((Func<Task>)(() => mwNoop.InvokeAsync(new DefaultHttpContext(), null!))).Should().ThrowAsync<ArgumentNullException>()).WithParameterName("executor");

        var filter = new ResilienceEndpointFilter();
        await ((Func<Task>)(async () => await filter.InvokeAsync(null!, _ => ValueTask.FromResult<object?>(null)))).Should().ThrowAsync<ArgumentNullException>();
        await ((Func<Task>)(async () => await filter.InvokeAsync(new DefaultEndpointFilterInvocationContext(new DefaultHttpContext()), null!))).Should().ThrowAsync<ArgumentNullException>();

        // 2. RouteEndpoint (non-whitespace RawText) vs plain Endpoint (null RawText) vs whitespace RoutePattern -> exact OperationName!
        var routeEp = new RouteEndpoint(_ => Task.CompletedTask, RoutePatternFactory.Parse("/orders/{id}"), 0, new EndpointMetadataCollection(new ResilienceEndpointMetadata("p1")), "RouteEp");
        var plainEp = new Endpoint(_ => Task.CompletedTask, new EndpointMetadataCollection(new ResilienceEndpointMetadata("p1")), "PlainEp");
        var wsRouteEp = new RouteEndpoint(_ => Task.CompletedTask, RoutePatternFactory.Parse("   "), 0, new EndpointMetadataCollection(new ResilienceEndpointMetadata("p1")), "WsEp");

        var ctxRoute = new DefaultHttpContext { RequestServices = sp };
        ctxRoute.Request.Method = "GET";
        ctxRoute.Request.Path = "/orders/42";
        ctxRoute.SetEndpoint(routeEp);
        await mwNoop.InvokeAsync(ctxRoute, capExec);
        capExec.LastOperationName.Should().Be("GET /orders/{id}");
        ctxRoute.Items.Should().NotContainKey("__EricksonLopez_Resilience_Enforced_p1");

        await filter.InvokeAsync(new DefaultEndpointFilterInvocationContext(ctxRoute), _ => ValueTask.FromResult<object?>("ok"));
        capExec.LastOperationName.Should().Be("GET /orders/{id}");
        ctxRoute.Items.Should().NotContainKey("__EricksonLopez_Resilience_Enforced_p1");

        var ctxPlain = new DefaultHttpContext { RequestServices = sp };
        ctxPlain.Request.Method = "POST";
        ctxPlain.Request.Path = "/raw-path";
        ctxPlain.SetEndpoint(plainEp);
        await mwNoop.InvokeAsync(ctxPlain, capExec);
        capExec.LastOperationName.Should().Be("POST /raw-path");
        await filter.InvokeAsync(new DefaultEndpointFilterInvocationContext(ctxPlain), _ => ValueTask.FromResult<object?>("ok"));
        capExec.LastOperationName.Should().Be("POST /raw-path");

        var ctxWs = new DefaultHttpContext { RequestServices = sp };
        ctxWs.Request.Method = "DELETE";
        ctxWs.Request.Path = "/ws-fallback";
        ctxWs.SetEndpoint(wsRouteEp);
        await mwNoop.InvokeAsync(ctxWs, capExec);
        capExec.LastOperationName.Should().Be("DELETE /ws-fallback");
        await filter.InvokeAsync(new DefaultEndpointFilterInvocationContext(ctxWs), _ => ValueTask.FromResult<object?>("ok"));
        capExec.LastOperationName.Should().Be("DELETE /ws-fallback");

        // 3. HasStarted == true on Attempt 1 (succeeds normally without throwing!), vs Attempt 2 with HasStarted == true (throws InvalidOperationException!),
        // vs exception thrown while HasStarted == true (aborts and rethrows original exception!)
        var startedFeature = new MutableResponseFeature { HasStartedValue = true };
        var ctxStarted1 = CreateContextWithFeature(startedFeature, sp, plainEp);
        capExec.SimulatedAttemptNumber = 1;
        await mwNoop.InvokeAsync(ctxStarted1, capExec);
        (await filter.InvokeAsync(new DefaultEndpointFilterInvocationContext(ctxStarted1), _ => ValueTask.FromResult<object?>("ok-attempt-1"))).Should().Be("ok-attempt-1");

        // Attempt 2 while HasStarted == true -> throws InvalidOperationException with non-empty message!
        capExec.SimulatedAttemptNumber = 2;
        var exMwAttempt2 = await ((Func<Task>)(() => mwNoop.InvokeAsync(ctxStarted1, capExec))).Should().ThrowAsync<InvalidOperationException>();
        exMwAttempt2.Which.Message.Should().Contain("Cannot retry an HTTP request after the response stream has already started");

        var exFilterAttempt2 = await ((Func<Task>)(async () => await filter.InvokeAsync(new DefaultEndpointFilterInvocationContext(ctxStarted1), _ => ValueTask.FromResult<object?>("unreachable"))))
            .Should().ThrowAsync<InvalidOperationException>();
        exFilterAttempt2.Which.Message.Should().Contain("Cannot retry an HTTP endpoint after the response stream has already started");

        // Attempt 1 throws IOException after setting HasStarted = true -> caught as ResponseStartedAbortException and rethrown as original IOException!
        capExec.SimulatedAttemptNumber = 1;
        var mwThrowAfterStart = new ResilienceMiddleware(_ =>
        {
            startedFeature.HasStartedValue = true;
            throw new IOException("broken-pipe-mid-stream");
        });
        await ((Func<Task>)(() => mwThrowAfterStart.InvokeAsync(ctxStarted1, capExec)))
            .Should().ThrowAsync<IOException>().WithMessage("broken-pipe-mid-stream");

        await ((Func<Task>)(async () => await filter.InvokeAsync(new DefaultEndpointFilterInvocationContext(ctxStarted1), _ =>
        {
            startedFeature.HasStartedValue = true;
            throw new IOException("filter-broken-pipe");
        }))).Should().ThrowAsync<IOException>().WithMessage("filter-broken-pipe");
    }

    private static HttpContext CreateContextWithFeature(MutableResponseFeature respFeature, IServiceProvider sp, Endpoint ep)
    {
        var features = new FeatureCollection();
        features.Set<IHttpRequestFeature>(new HttpRequestFeature { Method = "POST", Path = "/stream" });
        features.Set<IHttpResponseFeature>(respFeature);
        var ctx = new DefaultHttpContext(features) { RequestServices = sp };
        ctx.SetEndpoint(ep);
        return ctx;
    }

    private sealed class MutableResponseFeature : IHttpResponseFeature
    {
        public int StatusCode { get; set; } = 200;
        public string? ReasonPhrase { get; set; }
        public IHeaderDictionary Headers { get; set; } = new HeaderDictionary();
        public Stream Body { get; set; } = Stream.Null;
        public bool HasStartedValue { get; set; }
        public bool HasStarted => HasStartedValue;
        public void OnStarting(Func<object, Task> callback, object state) { }
        public void OnCompleted(Func<object, Task> callback, object state) { }
    }

    private sealed class CallbackHttpHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, int, Task<HttpResponseMessage>> _fn;
        private int _calls;
        public CallbackHttpHandler(Func<HttpRequestMessage, int, Task<HttpResponseMessage>> fn) => _fn = fn;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => _fn(request, Interlocked.Increment(ref _calls));
    }

    private sealed class DeclaredLengthHttpContent : HttpContent
    {
        private readonly byte[] _actual;
        public DeclaredLengthHttpContent(long declaredLength, int actualBytes)
        {
            _actual = new byte[actualBytes];
            Headers.ContentLength = declaredLength;
        }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => stream.WriteAsync(_actual, 0, _actual.Length);
        protected override bool TryComputeLength(out long length) { length = Headers.ContentLength ?? _actual.Length; return true; }
    }

    private sealed class ThrowingIfCalledExecutor : IResilienceExecutor
    {
        public ValueTask<TResult> ExecuteAsync<TResult>(string policyName, Func<ResilienceContext, ValueTask<TResult>> operation, ResilienceContext? context = null, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Executor must not be called when token is pre-canceled");
        public ValueTask ExecuteAsync(string policyName, Func<ResilienceContext, ValueTask> operation, ResilienceContext? context = null, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Executor must not be called");
        public ValueTask<TResult> ExecuteAsync<TResult>(string policyName, Func<CancellationToken, ValueTask<TResult>> operation, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Executor must not be called");
        public ValueTask ExecuteAsync(string policyName, Func<CancellationToken, ValueTask> operation, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Executor must not be called");
    }

    private sealed class UnmeasuredOversizedContent : HttpContent
    {
        private readonly byte[] _data;
        public UnmeasuredOversizedContent(byte[] data) => _data = data;
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => stream.WriteAsync(_data, 0, _data.Length);
        protected override bool TryComputeLength(out long length) { length = -1; return false; }
    }

    private sealed class CustomExceptionContent : HttpContent
    {
        private readonly Exception _ex;
        public CustomExceptionContent(Exception ex) => _ex = ex;
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => Task.FromException(_ex);
        protected override bool TryComputeLength(out long length) { length = -1; return false; }
    }

    private sealed class DisposableProbeResponse : HttpResponseMessage
    {
        public bool Disposed { get; private set; }
        public DisposableProbeResponse(HttpStatusCode status) : base(status) { }
        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }
    }

    private sealed class SimpleTwoAttemptExecutor : IResilienceExecutor
    {
        public async ValueTask<TResult> ExecuteAsync<TResult>(string policyName, Func<ResilienceContext, ValueTask<TResult>> operation, ResilienceContext? context = null, CancellationToken cancellationToken = default)
        {
            var ctx = context ?? ResilienceContext.Create(policyName, cancellationToken);
            _ = await operation(ctx);
            return await operation(ctx.WithAttemptNumber(2));
        }

        public ValueTask ExecuteAsync(string policyName, Func<ResilienceContext, ValueTask> operation, ResilienceContext? context = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public ValueTask<TResult> ExecuteAsync<TResult>(string policyName, Func<CancellationToken, ValueTask<TResult>> operation, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public ValueTask ExecuteAsync(string policyName, Func<CancellationToken, ValueTask> operation, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class SimpleRetryResultExecutor : IResilienceExecutor
    {
        public async ValueTask<TResult> ExecuteAsync<TResult>(string policyName, Func<ResilienceContext, ValueTask<TResult>> operation, ResilienceContext? context = null, CancellationToken cancellationToken = default)
        {
            var ctx = context ?? ResilienceContext.Create(policyName, cancellationToken);
            _ = await operation(ctx);
            return await operation(ctx.WithAttemptNumber(2));
        }

        public ValueTask ExecuteAsync(string policyName, Func<ResilienceContext, ValueTask> operation, ResilienceContext? context = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public ValueTask<TResult> ExecuteAsync<TResult>(string policyName, Func<CancellationToken, ValueTask<TResult>> operation, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public ValueTask ExecuteAsync(string policyName, Func<CancellationToken, ValueTask> operation, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class CapturingAttemptExecutor : IResilienceExecutor
    {
        public string? LastOperationName { get; private set; }
        public int SimulatedAttemptNumber { get; set; } = 1;

        public ValueTask<TResult> ExecuteAsync<TResult>(string policyName, Func<ResilienceContext, ValueTask<TResult>> operation, ResilienceContext? context = null, CancellationToken cancellationToken = default)
        {
            var ctx = (context ?? ResilienceContext.Create(policyName, cancellationToken)).WithAttemptNumber(SimulatedAttemptNumber);
            LastOperationName = ctx.OperationName;
            return operation(ctx);
        }

        public ValueTask ExecuteAsync(string policyName, Func<ResilienceContext, ValueTask> operation, ResilienceContext? context = null, CancellationToken cancellationToken = default)
        {
            var ctx = (context ?? ResilienceContext.Create(policyName, cancellationToken)).WithAttemptNumber(SimulatedAttemptNumber);
            LastOperationName = ctx.OperationName;
            return operation(ctx);
        }

        public ValueTask<TResult> ExecuteAsync<TResult>(string policyName, Func<CancellationToken, ValueTask<TResult>> operation, CancellationToken cancellationToken = default) => operation(cancellationToken);
        public ValueTask ExecuteAsync(string policyName, Func<CancellationToken, ValueTask> operation, CancellationToken cancellationToken = default) => operation(cancellationToken);
    }
}
