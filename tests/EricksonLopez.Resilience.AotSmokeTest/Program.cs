// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Mediator;
using EricksonLopez.Resilience;
using EricksonLopez.Resilience.AspNetCore.Extensions;
using EricksonLopez.Resilience.AspNetCore.HealthChecks;
using EricksonLopez.Resilience.AspNetCore.Http;
using EricksonLopez.Resilience.AspNetCore.Metadata;
using EricksonLopez.Resilience.Builder;
using EricksonLopez.Resilience.Classification;
using EricksonLopez.Resilience.DependencyInjection;
using EricksonLopez.Resilience.Exceptions;
using EricksonLopez.Resilience.Mediator.Behaviors;
using EricksonLopez.Resilience.Mediator.Contracts;
using EricksonLopez.Resilience.Mediator.Extensions;
using EricksonLopez.Resilience.NativeAotTests;
using EricksonLopez.Resilience.OpenTelemetry;
using EricksonLopez.Resilience.Options;
using EricksonLopez.Resilience.Pipelines;
using EricksonLopez.Resilience.Polly.Builders;
using EricksonLopez.Result;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

Console.WriteLine("==================================================");
Console.WriteLine(" EricksonLopez.Resilience NativeAOT Test Suite    ");
Console.WriteLine("==================================================");

int passedTests = 0;

void Assert([DoesNotReturnIf(false)] bool condition, string testName)
{
    if (!condition)
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"[FAIL] {testName}");
        Console.ResetColor();
        throw new InvalidOperationException($"Assertion failed for: {testName}");
    }

    passedTests++;
    Console.WriteLine($"[PASS] {testName}");
}

// 1. ResilienceContext & Properties
Console.WriteLine("\n--- 1. ResilienceContext Invariants & Immutability ---");

var context = ResilienceContext.Create("payment-policy")
    .WithOperationName("AuthorizePayment")
    .WithCorrelationId("corr-12345")
    .WithTenantId("tenant-abc")
    .WithAttemptNumber(2)
    .SetProperty("custom_flag", true);

Assert(context.PolicyName == "payment-policy", "PolicyName is set correctly");
Assert(context.OperationName == "AuthorizePayment", "OperationName is set correctly");
Assert(context.CorrelationId == "corr-12345", "CorrelationId is set correctly");
Assert(context.TenantId == "tenant-abc", "TenantId is set correctly");
Assert(context.AttemptNumber == 2, "AttemptNumber is set correctly");
Assert(context.TryGetProperty<bool>("custom_flag", out var flag) && flag, "Custom property stored and retrieved");

// 2. Error & Result Classification
Console.WriteLine("\n--- 2. Result & Error Retry Classification ---");

var classifier = ResultRetryClassifier.Instance;
var successResult = Result<string>.Success("ok");
Assert(classifier.ClassifyResult(successResult) == RetryabilityDecision.DoNotRetry, "Success result returns DoNotRetry");

var transientError = new Error("ERR_DB_HICCUP", "Database busy", ErrorType.Unavailable, ErrorSeverity.Error, ErrorRetryability.Transient);
var failureResult = Result<string>.Failure(transientError);
Assert(classifier.ClassifyResult(failureResult) == RetryabilityDecision.Retry, "Transient result failure returns Retry");

var permError = new Error("ERR_VALIDATION", "Invalid email", ErrorType.Validation, ErrorSeverity.Error, ErrorRetryability.Permanent);
Assert(classifier.ClassifyError(permError) == RetryabilityDecision.DoNotRetry, "Permanent validation error returns DoNotRetry");

var socketEx = new System.Net.Sockets.SocketException((int)System.Net.Sockets.SocketError.TimedOut);
Assert(TransientExceptionClassifier.IsTransient(socketEx), "SocketException is recognized as transient");

var timeoutEx = new ResilienceTimeoutException(TimeSpan.FromSeconds(5), "payment-policy");
Assert(TransientExceptionClassifier.IsTransient(timeoutEx), "ResilienceTimeoutException is transient");

var wrappedTimeoutTce = new TaskCanceledException("HTTP timeout", new TimeoutException("Socket read timeout"));
Assert(classifier.ClassifyException(wrappedTimeoutTce) == RetryabilityDecision.Retry, "TaskCanceledException wrapping TimeoutException is classified as Retry");

var simulatedDeadlockEx = new SimulatedSqlDeadlockException(1205);
Assert(DbExceptionTransientClassifier.Instance.IsTransient(simulatedDeadlockEx), "DbExceptionTransientClassifier detects SQL deadlock 1205 under NativeAOT");
Assert(classifier.ClassifyException(simulatedDeadlockEx) == RetryabilityDecision.Retry, "ResultRetryClassifier classifies SQL deadlock 1205 as Retry under NativeAOT");

var simulatedPgDeadlockEx = new SimulatedPostgresDeadlockException("40P01");
Assert(DbExceptionTransientClassifier.Instance.IsTransient(simulatedPgDeadlockEx), "DbExceptionTransientClassifier detects Postgres deadlock 40P01 under NativeAOT");

// 3. Polly Pipeline Execution (Retry Strategy)
Console.WriteLine("\n--- 3. Polly Pipeline Execution (Retry Strategy) ---");

var retryBuilder = new ResiliencePipelineBuilder("aot-retry-policy");
int retryCallbacks = 0;

retryBuilder.AddRetry(opt =>
{
    opt.MaxRetryAttempts = 3;
    opt.Delay = TimeSpan.FromMilliseconds(5);
    opt.BackoffType = BackoffType.Constant;
    opt.ShouldHandleException = ex => ex is IOException;
    opt.OnRetry = ctx =>
    {
        retryCallbacks++;
        return ValueTask.CompletedTask;
    };
});

var retryPipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(retryBuilder);
int executionAttempts = 0;

var retryResult = await retryPipeline.ExecuteAsync<string>(async ct =>
{
    executionAttempts++;
    if (executionAttempts < 3)
    {
        throw new IOException("Transient network glitch");
    }
    return await ValueTask.FromResult("Recovered");
});

Assert(retryResult == "Recovered", "Pipeline returns recovered value after retries");
Assert(executionAttempts == 3, "Operation executed 3 times");
Assert(retryCallbacks == 2, "OnRetry callback invoked twice");

// 4. Polly Pipeline Execution (Circuit Breaker & Timeout)
Console.WriteLine("\n--- 4. Circuit Breaker & Timeout Strategies ---");

var cbBuilder = new ResiliencePipelineBuilder("aot-cb-policy");
cbBuilder.AddCircuitBreaker(opt =>
{
    opt.FailureRatio = 0.5;
    opt.MinimumThroughput = 2;
    opt.SamplingDuration = TimeSpan.FromSeconds(5);
    opt.BreakDuration = TimeSpan.FromMilliseconds(500);
    opt.ShouldHandleException = ex => ex is InvalidOperationException;
});

var cbPipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(cbBuilder);

for (int i = 0; i < 2; i++)
{
    try
    {
        await cbPipeline.ExecuteAsync<string>(ct => throw new InvalidOperationException("Fail"));
    }
    catch (InvalidOperationException)
    {
        // Expected initial failures
    }
}

bool circuitTripped = false;
try
{
    await cbPipeline.ExecuteAsync<string>(ct => ValueTask.FromResult("ok"));
}
catch (CircuitBrokenException)
{
    circuitTripped = true;
}
Assert(circuitTripped, "Circuit breaker tripped and threw CircuitBrokenException");

// Timeout test
var timeoutBuilder = new ResiliencePipelineBuilder("aot-timeout-policy");
timeoutBuilder.AddTimeout(new TimeoutStrategyOptions { Timeout = TimeSpan.FromMilliseconds(50) });
var timeoutPipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(timeoutBuilder);

bool timeoutThrown = false;
try
{
    await timeoutPipeline.ExecuteAsync<string>(async ct =>
    {
        await Task.Delay(500, ct);
        return "late";
    });
}
catch (ResilienceTimeoutException)
{
    timeoutThrown = true;
}
Assert(timeoutThrown, "Timeout pipeline threw ResilienceTimeoutException");

// 5. Dependency Injection & Executor Resolution
Console.WriteLine("\n--- 5. Dependency Injection & Resilience Executor ---");

var services = new ServiceCollection();
services.AddEricksonLopezResilience();
services.AddResiliencePolicy("order-service-policy", b =>
{
    b.AddRetry(opt =>
    {
        opt.MaxRetryAttempts = 2;
        opt.Delay = TimeSpan.FromMilliseconds(5);
    });
});

var serviceProvider = services.BuildServiceProvider();
var executor = serviceProvider.GetRequiredService<IResilienceExecutor>();
var registry = serviceProvider.GetRequiredService<IResiliencePipelineRegistry>();

Assert(registry.TryGetPipeline("order-service-policy", out var resolvedPipeline) && resolvedPipeline != null, "Policy registered and resolved from DI registry");

var execOutput = await executor.ExecuteAsync("order-service-policy", async ctx =>
{
    await Task.Yield();
    return 42;
});
Assert(execOutput == 42, "IResilienceExecutor executes operation successfully");

// 6. Mediator Behavior Integration
Console.WriteLine("\n--- 6. Mediator Resilience Behavior ---");

var mediatorServices = new ServiceCollection();
mediatorServices.AddEricksonLopezResilience();
mediatorServices.AddResiliencePolicy("query-policy", b =>
{
    b.AddTimeout(new TimeoutStrategyOptions { Timeout = TimeSpan.FromSeconds(5) });
});
mediatorServices.AddResiliencePipelineBehavior();

var mediatorProvider = mediatorServices.BuildServiceProvider();
var mediatorExecutor = mediatorProvider.GetRequiredService<IResilienceExecutor>();

var behavior = new ResiliencePipelineBehavior<SampleResilientQuery, Result<string>>(mediatorExecutor);
var sampleQuery = new SampleResilientQuery();
var mockNext = new AotMockNext();

var mediatorResponse = await behavior.Handle(sampleQuery, mockNext, CancellationToken.None);
Assert(mediatorResponse.IsSuccess && mediatorResponse.Value == "AotQuerySuccess", "ResiliencePipelineBehavior executed successfully");

// 7. OpenTelemetry Diagnostics Validation
Console.WriteLine("\n--- 7. OpenTelemetry Diagnostics ---");

ResilienceMeter.RecordExecution("test-policy", "Process", 15.2, true, "tenant-1");
ResilienceMeter.RecordRetry("test-policy", "Process", 1, "tenant-1");
ResilienceMeter.RecordCircuitStateChange("test-policy", CircuitBreakerState.Open, "tenant-1");
ResilienceMeter.RecordTimeout("test-policy", "Process", "tenant-1");
ResilienceMeter.RecordRateLimitRejection("test-policy", "Process", "tenant-1");

Assert(ResilienceMeter.MeterName == "EricksonLopez.Resilience", "Meter name is EricksonLopez.Resilience");
Assert(ResilienceActivitySource.SourceName == "EricksonLopez.Resilience", "ActivitySource name is EricksonLopez.Resilience");

// 8. Typed Pipelines & Fallback
Console.WriteLine("\n--- 8. Typed Pipelines & Fallback ---");

var typedBuilder = new ResiliencePipelineBuilder<string>("aot-typed-fallback");
typedBuilder.AddFallback(new FallbackStrategyOptions<string>
{
    FallbackAction = _ => ValueTask.FromResult("AotFallbackValue"),
    ShouldHandleException = _ => true
});

var typedPipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(typedBuilder);
var fallbackResult = await typedPipeline.ExecuteAsync(ct => throw new InvalidOperationException("AOT Error"));
Assert(fallbackResult == "AotFallbackValue", "Typed pipeline fallback executed in Native AOT");

var passthroughVal = await PassthroughResiliencePipeline.For<int>().ExecuteAsync(_ => ValueTask.FromResult(777));
Assert(passthroughVal == 777, "PassthroughResiliencePipeline.For<TResult>() executes under Native AOT");

// 9. Parallel Hedging (HedgedActionGenerator) & RateLimiter OnRejected
Console.WriteLine("\n--- 9. Parallel Hedging & RateLimiter OnRejected ---");

var hedgeBuilder = new ResiliencePipelineBuilder<string>("aot-hedging");
hedgeBuilder.AddHedging(new HedgingStrategyOptions<string>
{
    MaxHedgedAttempts = 1,
    Delay = TimeSpan.FromMilliseconds(15),
    HedgedActionGenerator = hCtx => () => ValueTask.FromResult($"AotReplica-{hCtx.AttemptNumber}")
});
using var hedgePipeline = hedgeBuilder.Build();
var hedgedVal = await hedgePipeline.ExecuteAsync(async ct =>
{
    await Task.Delay(1000, ct);
    return "PrimarySlow";
});
Assert(hedgedVal == "AotReplica-1", "HedgedActionGenerator executes secondary replica under Native AOT");

var rateRejectedInvoked = false;
var rateBuilder = new ResiliencePipelineBuilder("aot-ratelimit");
rateBuilder.AddRateLimiter(new RateLimiterStrategyOptions
{
    LimiterType = RateLimiterType.FixedWindow,
    PermitLimit = 1,
    QueueLimit = 0,
    Window = TimeSpan.FromSeconds(10),
    OnRejected = _ =>
    {
        rateRejectedInvoked = true;
        return ValueTask.CompletedTask;
    }
});
using var ratePipeline = rateBuilder.Build();
await ratePipeline.ExecuteAsync(_ => ValueTask.CompletedTask);
try
{
    await ratePipeline.ExecuteAsync(_ => ValueTask.CompletedTask);
}
catch (RateLimitRejectedException)
{
}
Assert(rateRejectedInvoked, "RateLimiter OnRejected callback executes under Native AOT");

// 10. AOT-Safe Configuration Binding & GeneratedRegex Redaction
Console.WriteLine("\n--- 10. Configuration Binding & GeneratedRegex Redaction ---");

var aotConfig = new ConfigurationBuilder()
    .AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["Resilience:CfgPolicy:RateLimiter:PermitLimit"] = "50",
        ["Resilience:CfgPolicy:RateLimiter:LimiterType"] = "SlidingWindow",
        ["Resilience:CfgPolicy:Timeout:TimeoutMilliseconds"] = "250",
        ["Resilience:CfgPolicy:Retry:MaxRetryAttempts"] = "2",
        ["Resilience:CfgPolicy:Retry:DelayMilliseconds"] = "10",
        ["Resilience:CfgPolicy:Retry:BackoffType"] = "ExponentialWithJitter"
    })
    .Build();

var cfgServices = new ServiceCollection();
cfgServices.AddResiliencePolicyFromConfiguration("aot-cfg-policy", aotConfig.GetSection("Resilience:CfgPolicy"));
cfgServices.AddResiliencePipeline<string>("aot-keyed-typed", b =>
    b.AddFallback(fb => fb.FallbackAction = _ => ValueTask.FromResult("KeyedFallback")));

await using var cfgProvider = cfgServices.BuildServiceProvider();
var cfgRegistry = cfgProvider.GetRequiredService<IResiliencePipelineRegistry>();
Assert(cfgRegistry.TryGetPipeline("aot-cfg-policy", out _), "Configuration-bound policy compiled without reflection under Native AOT");
var keyedTyped = cfgProvider.GetRequiredKeyedService<IResiliencePipeline<string>>("aot-keyed-typed");
Assert(await keyedTyped.ExecuteAsync(_ => throw new IOException("boom")) == "KeyedFallback", "Keyed typed pipeline resolved from DI under Native AOT");

var redacted = ResilienceActivitySource.SanitizeString("""https://admin:Secret123@db.local {"password":"MySecretPassword"}""");
Assert(redacted != null && !redacted.Contains("Secret123") && !redacted.Contains("MySecretPassword"), "GeneratedRegex credential sanitization runs under Native AOT");

// 11. AspNetCore & Outbound HttpClient Handler Verification
Console.WriteLine("\n--- 11. AspNetCore & Outbound HttpClient Handler ---");

var metadata = new ResilienceEndpointMetadata("aot-cfg-policy");
Assert(metadata.ToString() == "aot-cfg-policy", "ResilienceEndpointMetadata works under Native AOT");

var healthCheck = new ResilienceCircuitBreakerHealthCheck("aot-cb", () => CircuitBreakerState.Closed);
var healthResult = await healthCheck.CheckHealthAsync(new HealthCheckContext());
Assert(healthResult.Status == HealthStatus.Healthy, "ResilienceCircuitBreakerHealthCheck reports Healthy under Native AOT");

var httpAttempts = 0;
using var delegatingHandler = new ResilienceDelegatingHandler(
    cfgProvider.GetRequiredService<IResilienceExecutor>(),
    "aot-cfg-policy")
{
    InnerHandler = new AotStubHttpHandler(() =>
    {
        httpAttempts++;
        if (httpAttempts == 1)
        {
            throw new HttpRequestException("Transient network error", null, HttpStatusCode.ServiceUnavailable);
        }

        return new HttpResponseMessage(HttpStatusCode.OK);
    })
};
using var httpClient = new HttpClient(delegatingHandler);
using var httpResp = await httpClient.GetAsync("https://aot.example.test/health");
Assert(httpResp.StatusCode == HttpStatusCode.OK && httpAttempts == 2, "ResilienceDelegatingHandler retries outbound HTTP calls under Native AOT");

Console.WriteLine("\n==================================================");
Console.WriteLine($" ALL {passedTests} NATIVE AOT SUITE TESTS PASSED SUCCESSFULLY! ");
Console.WriteLine("=== AOT Validator: OK ===");
Console.WriteLine("==================================================");

internal sealed class AotStubHttpHandler : HttpMessageHandler
{
    private readonly Func<HttpResponseMessage> _factory;

    public AotStubHttpHandler(Func<HttpResponseMessage> factory) => _factory = factory;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(_factory());
}

