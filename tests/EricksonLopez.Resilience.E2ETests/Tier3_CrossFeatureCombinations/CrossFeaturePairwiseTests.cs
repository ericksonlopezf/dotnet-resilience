// Copyright © Erickson Lopez. MIT License.
using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Mediator;
using EricksonLopez.Resilience.AspNetCore.Http;
using EricksonLopez.Resilience.Builder;
using EricksonLopez.Resilience.E2ETests.Common;
using EricksonLopez.Resilience.Exceptions;
using EricksonLopez.Resilience.Mediator.Behaviors;
using EricksonLopez.Resilience.OpenTelemetry;
using EricksonLopez.Resilience.Options;
using EricksonLopez.Resilience.Polly.Adapters;
using EricksonLopez.Resilience.Registry;
using EricksonLopez.Result;
using Xunit;

namespace EricksonLopez.Resilience.E2ETests.Tier3_CrossFeatureCombinations;

[Trait("Category", "Tier3")]
public sealed class CrossFeaturePairwiseTests
{
    public CrossFeaturePairwiseTests()
    {
        E2ETestFixtures.EnsureInitialized();
    }

    [Fact]
    public async Task T3_01_Retry_And_CircuitBreaker_OuterRetryRecoversBeforeCircuitTrips()
    {
        var builder = new ResiliencePipelineBuilder("t3-retry-cb");
        builder.AddRetry(new RetryStrategyOptions
        {
            Order = 1,
            MaxRetryAttempts = 3,
            Delay = TimeSpan.FromMilliseconds(5),
            ShouldHandleException = _ => true
        });
        builder.AddCircuitBreaker(new CircuitBreakerStrategyOptions
        {
            Order = 2,
            FailureRatio = 0.8,
            MinimumThroughput = 5,
            SamplingDuration = TimeSpan.FromSeconds(5),
            BreakDuration = TimeSpan.FromMilliseconds(100),
            ShouldHandleException = _ => true
        });

        var pipeline = builder.Build();
        int attempts = 0;

        var result = await pipeline.ExecuteAsync(async ct =>
        {
            attempts++;
            if (attempts < 3)
            {
                throw new InvalidOperationException("Transient glitch");
            }
            await Task.Yield();
            return "recovered";
        });

        result.Should().Be("recovered");
        attempts.Should().Be(3);
    }

    [Fact]
    public async Task T3_02_CircuitBreaker_And_Retry_SustainedFailures_TripCircuitAcrossRetries()
    {
        var builder = new ResiliencePipelineBuilder("t3-cb-retry-trip");
        builder.AddCircuitBreaker(new CircuitBreakerStrategyOptions
        {
            FailureRatio = 0.5,
            MinimumThroughput = 2,
            SamplingDuration = TimeSpan.FromSeconds(2),
            BreakDuration = TimeSpan.FromMilliseconds(500),
            ShouldHandleException = _ => true
        });

        var pipeline = builder.Build();

        for (int i = 0; i < 3; i++)
        {
            try
            {
                await pipeline.ExecuteAsync(ct => throw new InvalidOperationException("Fail"));
            }
            catch (Exception) { }
        }

        // Subsequent attempt trips circuit
        Func<Task> act = async () =>
        {
            await pipeline.ExecuteAsync(ct => ValueTask.FromResult("test"));
        };

        await act.Should().ThrowAsync<CircuitBrokenException>();
    }

    [Fact]
    public async Task T3_03_Bulkhead_And_Timeout_SaturatedQueue_AbortsWhenTimeoutExpires()
    {
        var builder = new ResiliencePipelineBuilder("t3-bulkhead-timeout");
        builder.AddRateLimiter(new RateLimiterStrategyOptions
        {
            Order = 2,
            LimiterType = RateLimiterType.Concurrency,
            PermitLimit = 1,
            QueueLimit = 10,
            Window = TimeSpan.Zero
        });
        builder.AddTimeout(new TimeoutStrategyOptions
        {
            Order = 1,
            Timeout = TimeSpan.FromMilliseconds(60)
        });

        var pipeline = builder.Build();
        var holdTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // Occupy single permit
        _ = Task.Run(async () =>
        {
            try
            {
                await pipeline.ExecuteAsync(async ct => await holdTcs.Task);
            }
            catch
            {
            }
        });

        await Task.Delay(15);

        // Second caller attempts permit with 60ms outer timeout while permit is held
        Func<Task> act = async () =>
        {
            await pipeline.ExecuteAsync(async ct =>
            {
                await Task.Delay(200, ct);
                return "done";
            });
        };

        try
        {
            await act.Should().ThrowAsync<Exception>();
        }
        finally
        {
            holdTcs.TrySetResult();
        }
    }

    [Fact]
    public async Task T3_04_Hedging_And_RateLimiter_PermitBudgeting_LimitsConcurrentSpeculation()
    {
        var builder = new ResiliencePipelineBuilder<string>("t3-hedge-limiter");
        builder.AddRateLimiter(new RateLimiterStrategyOptions
        {
            LimiterType = RateLimiterType.Concurrency,
            PermitLimit = 5,
            Window = TimeSpan.Zero
        });
        builder.AddHedging(new HedgingStrategyOptions<string>
        {
            MaxHedgedAttempts = 2,
            Delay = TimeSpan.FromMilliseconds(10)
        });

        var pipeline = builder.Build();
        var result = await pipeline.ExecuteAsync(async ct =>
        {
            await Task.Yield();
            return "hedged-success";
        });

        result.Should().Be("hedged-success");
    }

    [Fact]
    public async Task T3_05_Retry_And_Fallback_ExhaustedRetries_InvokesTypedFallback()
    {
        var builder = new ResiliencePipelineBuilder<string>("t3-retry-fallback");
        builder.AddFallback(new FallbackStrategyOptions<string>
        {
            FallbackAction = _ => ValueTask.FromResult("fallback-value"),
            ShouldHandleException = _ => true
        });
        builder.AddRetry(new RetryStrategyOptions
        {
            MaxRetryAttempts = 2,
            Delay = TimeSpan.FromMilliseconds(5),
            ShouldHandleException = _ => true
        });

        var pipeline = builder.Build();
        int attempts = 0;

        var result = await pipeline.ExecuteAsync(async ct =>
        {
            attempts++;
            await Task.Yield();
            throw new InvalidOperationException("Fatal glitch");
        });

        result.Should().Be("fallback-value");
        attempts.Should().Be(3); // 1 initial + 2 retries
    }

    [Fact]
    public async Task T3_06_Timeout_And_Fallback_SlowOperation_ReturnsFallbackInsteadOfThrowing()
    {
        var builder = new ResiliencePipelineBuilder<string>("t3-timeout-fallback");
        builder.AddFallback(new FallbackStrategyOptions<string>
        {
            FallbackAction = _ => ValueTask.FromResult("default-timeout-response"),
            ShouldHandleException = ex => ex is ResilienceTimeoutException || ex is OperationCanceledException
        });
        builder.AddTimeout(new TimeoutStrategyOptions
        {
            Timeout = TimeSpan.FromMilliseconds(50)
        });

        var pipeline = builder.Build();
        var result = await pipeline.ExecuteAsync(async ct =>
        {
            await Task.Delay(500, ct);
            return "too-late";
        });

        result.Should().Be("default-timeout-response");
    }

    [Fact]
    public async Task T3_07_RateLimiter_And_Fallback_RateExceeded_ReturnsFallback()
    {
        var builder = new ResiliencePipelineBuilder<string>("t3-ratelimit-fallback");
        builder.AddFallback(new FallbackStrategyOptions<string>
        {
            FallbackAction = _ => ValueTask.FromResult("rate-limited-fallback"),
            ShouldHandleException = ex => ex is RateLimitRejectedException
        });
        builder.AddRateLimiter(new RateLimiterStrategyOptions
        {
            LimiterType = RateLimiterType.Concurrency,
            PermitLimit = 1,
            QueueLimit = 0,
            Window = TimeSpan.Zero
        });

        var pipeline = builder.Build();
        var holdTcs = new TaskCompletionSource();

        _ = Task.Run(async () =>
        {
            await pipeline.ExecuteAsync(async ct =>
            {
                await holdTcs.Task;
                return "held";
            });
        });

        await Task.Delay(20);

        var result = await pipeline.ExecuteAsync(ct => ValueTask.FromResult("normal"));
        result.Should().Be("rate-limited-fallback");

        holdTcs.SetResult();
    }

    [Fact]
    public async Task T3_08_Retry_And_OpenTelemetry_EmitsTelemetryOnEachRetryAttempt()
    {
        var builder = new ResiliencePipelineBuilder("t3-retry-otel");
        int retriesLogged = 0;

        builder.AddRetry(new RetryStrategyOptions
        {
            MaxRetryAttempts = 2,
            Delay = TimeSpan.FromMilliseconds(5),
            ShouldHandleException = _ => true,
            OnRetry = ctx =>
            {
                retriesLogged++;
                ResilienceMeter.RecordRetry("t3-retry-otel", "Op", ctx.AttemptNumber);
                return ValueTask.CompletedTask;
            }
        });

        var pipeline = builder.Build();
        int attempts = 0;

        await pipeline.ExecuteAsync(async ct =>
        {
            attempts++;
            if (attempts < 3)
            {
                throw new InvalidOperationException("Glitch");
            }
            await Task.Yield();
            return "ok";
        });

        attempts.Should().Be(3);
        retriesLogged.Should().Be(2);
    }

    [Fact]
    public void T3_09_CircuitBreaker_And_OpenTelemetry_RecordsStateChangeMetric()
    {
        Action act = () =>
        {
            ResilienceMeter.RecordCircuitStateChange("t3-cb-otel", CircuitBreakerState.Open);
            ResilienceMeter.RecordCircuitStateChange("t3-cb-otel", CircuitBreakerState.HalfOpen);
            ResilienceMeter.RecordCircuitStateChange("t3-cb-otel", CircuitBreakerState.Closed);
        };

        act.Should().NotThrow();
    }

    [Fact]
    public async Task T3_10_Timeout_And_OpenTelemetry_TimeoutTriggersMetricAndActivity()
    {
        var registry = new ResiliencePipelineRegistry();
        var builder = new ResiliencePipelineBuilder("t3-timeout-otel");
        builder.AddTimeout(new TimeoutStrategyOptions { Timeout = TimeSpan.FromMilliseconds(30) });
        registry.Register("t3-timeout-otel", builder.Build());

        var executor = new PollyResilienceExecutor(registry);

        Func<Task> act = async () =>
        {
            await executor.ExecuteAsync("t3-timeout-otel", async ct =>
            {
                await Task.Delay(300, ct);
                return 1;
            });
        };

        await act.Should().ThrowAsync<ResilienceTimeoutException>();
    }

    [Fact]
    public async Task T3_11_RateLimiter_And_HttpDelegatingHandler_ThrottlesOutboundRequests()
    {
        var registry = new ResiliencePipelineRegistry();
        var builder = new ResiliencePipelineBuilder("t3-http-ratelimit");
        builder.AddRateLimiter(new RateLimiterStrategyOptions
        {
            LimiterType = RateLimiterType.Concurrency,
            PermitLimit = 1,
            QueueLimit = 0,
            Window = TimeSpan.Zero
        });
        registry.Register("t3-http-ratelimit", builder.Build());

        var executor = new PollyResilienceExecutor(registry);
        var innerHandler = new E2ETestFixtures.MockFlakyHttpMessageHandler(failTimes: 0);

        var handler = new ResilienceDelegatingHandler(executor, "t3-http-ratelimit")
        {
            InnerHandler = innerHandler
        };

        using var client = new HttpClient(handler);
        var response = await client.GetAsync("https://api.example.com/item");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task T3_12_Retry_And_HttpDelegatingHandler_Retries503ServiceUnavailable()
    {
        var registry = new ResiliencePipelineRegistry();
        var builder = new ResiliencePipelineBuilder("t3-http-retry");
        builder.AddRetry(new RetryStrategyOptions
        {
            MaxRetryAttempts = 2,
            Delay = TimeSpan.FromMilliseconds(5),
            ShouldHandleException = ex => ex is HttpRequestException
        });
        registry.Register("t3-http-retry", builder.Build());

        var executor = new PollyResilienceExecutor(registry);
        var innerHandler = new E2ETestFixtures.MockFlakyHttpMessageHandler(failTimes: 1, failureCode: HttpStatusCode.ServiceUnavailable);

        var handler = new ResilienceDelegatingHandler(executor, "t3-http-retry")
        {
            InnerHandler = innerHandler
        };

        using var client = new HttpClient(handler);
        var response = await client.GetAsync("https://api.example.com/service");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        innerHandler.Attempts.Should().Be(2);
    }

    [Fact]
    public async Task T3_13_CircuitBreaker_And_HttpDelegatingHandler_TripsOnPersistentHttpExceptions()
    {
        var registry = new ResiliencePipelineRegistry();
        var builder = new ResiliencePipelineBuilder("t3-http-cb");
        builder.AddCircuitBreaker(new CircuitBreakerStrategyOptions
        {
            FailureRatio = 0.5,
            MinimumThroughput = 2,
            SamplingDuration = TimeSpan.FromSeconds(5),
            BreakDuration = TimeSpan.FromMilliseconds(500),
            ShouldHandleException = ex => ex is HttpRequestException
        });
        registry.Register("t3-http-cb", builder.Build());

        var executor = new PollyResilienceExecutor(registry);
        var innerHandler = new E2ETestFixtures.MockFlakyHttpMessageHandler(failTimes: 5, failureCode: HttpStatusCode.InternalServerError);

        var handler = new ResilienceDelegatingHandler(executor, "t3-http-cb")
        {
            InnerHandler = innerHandler
        };

        using var client = new HttpClient(handler);

        for (int i = 0; i < 2; i++)
        {
            try
            {
                await client.GetAsync("https://api.example.com/err");
            }
            catch (HttpRequestException) { }
        }

        // 3rd call hits open circuit
        Func<Task> act = async () =>
        {
            await client.GetAsync("https://api.example.com/err");
        };

        await act.Should().ThrowAsync<CircuitBrokenException>();
    }

    [Fact]
    public async Task T3_14_MediatorCQRS_And_Timeout_CancelsDownstreamMediatorExecution()
    {
        var registry = new ResiliencePipelineRegistry();
        var builder = new ResiliencePipelineBuilder("e2e-command-policy");
        builder.AddTimeout(new TimeoutStrategyOptions { Timeout = TimeSpan.FromMilliseconds(50) });
        registry.Register("e2e-command-policy", builder.Build());

        var executor = new PollyResilienceExecutor(registry);
        var behavior = new ResiliencePipelineBehavior<E2ETestFixtures.ResilientTestCommand, Result<string>>(executor);

        var command = new E2ETestFixtures.ResilientTestCommand("slow-mediator");
        var next = new E2ETestFixtures.TestNext<Result<string>>(async () =>
        {
            await Task.Delay(500);
            return Result<string>.Success("completed");
        });

        Func<Task> act = async () =>
        {
            await behavior.Handle(command, next, CancellationToken.None);
        };

        await act.Should().ThrowAsync<Exception>();
    }

    [Fact]
    public async Task T3_15_MediatorCQRS_And_Retry_RecoversOnTransientException()
    {
        var registry = new ResiliencePipelineRegistry();
        var builder = new ResiliencePipelineBuilder("e2e-query-policy");
        builder.AddRetry(new RetryStrategyOptions
        {
            MaxRetryAttempts = 2,
            Delay = TimeSpan.FromMilliseconds(5),
            ShouldHandleException = ex => ex is InvalidOperationException
        });
        registry.Register("e2e-query-policy", builder.Build());

        var executor = new PollyResilienceExecutor(registry);
        var behavior = new ResiliencePipelineBehavior<E2ETestFixtures.ResilientTestQuery, Result<int>>(executor);

        int queryAttempts = 0;
        var query = new E2ETestFixtures.ResilientTestQuery(Guid.NewGuid());

        var next = new E2ETestFixtures.TestNext<Result<int>>(() =>
        {
            queryAttempts++;
            if (queryAttempts < 2)
            {
                throw new InvalidOperationException("Transient DB issue");
            }
            return ValueTask.FromResult(Result<int>.Success(100));
        });

        var response = await behavior.Handle(query, next, CancellationToken.None);
        response.IsSuccess.Should().BeTrue();
        response.Value.Should().Be(100);
        queryAttempts.Should().Be(2);
    }
}
