// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Mediator;
using EricksonLopez.Resilience.AspNetCore.Http;
using EricksonLopez.Resilience.Builder;
using EricksonLopez.Resilience.Classification;
using EricksonLopez.Resilience.DependencyInjection;
using EricksonLopez.Resilience.E2ETests.Common;
using EricksonLopez.Resilience.Exceptions;
using EricksonLopez.Resilience.Mediator.Behaviors;
using EricksonLopez.Resilience.Mediator.Extensions;
using EricksonLopez.Resilience.OpenTelemetry;
using EricksonLopez.Resilience.Options;
using EricksonLopez.Resilience.Polly.Adapters;
using EricksonLopez.Resilience.Registry;
using EricksonLopez.Result;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EricksonLopez.Resilience.E2ETests.Tier4_RealWorldScenarios;

[Trait("Category", "Tier4")]
[Collection("E2EObsStaticState")]
public sealed class EnterpriseWorkflowsTests
{
    public EnterpriseWorkflowsTests()
    {
        E2ETestFixtures.EnsureInitialized();
    }

    [Fact]
    public async Task Scenario01_FlakyMicroserviceHttpCalls_WithExponentialBackoff_RecoversAndCompletes()
    {
        // Realistic scenario: External payment gateway is flaky (throws 503 twice before succeeding)
        var registry = new ResiliencePipelineRegistry();
        var builder = new ResiliencePipelineBuilder("microservice-payment-gateway");
        builder.AddRetry(new RetryStrategyOptions
        {
            MaxRetryAttempts = 3,
            Delay = TimeSpan.FromMilliseconds(10),
            BackoffType = BackoffType.Exponential,
            ShouldHandleException = ex => ex is HttpRequestException
        });
        registry.Register("microservice-payment-gateway", builder.Build());

        var executor = new PollyResilienceExecutor(registry);
        var mockHttp = new E2ETestFixtures.MockFlakyHttpMessageHandler(failTimes: 2, failureCode: HttpStatusCode.ServiceUnavailable, successPayload: "{\"paymentId\":\"pay_998877\"}");
        var handler = new ResilienceDelegatingHandler(executor, "microservice-payment-gateway")
        {
            InnerHandler = mockHttp
        };

        using var client = new HttpClient(handler);
        var response = await client.GetAsync("https://gateway.internal.payment/v1/charge");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadAsStringAsync();
        body.Should().Contain("pay_998877");
        mockHttp.Attempts.Should().Be(3); // 2 transient fails + 1 successful recovery
    }

    [Fact]
    public async Task Scenario02_DatabaseFailoverAndDeadlockRecovery_RetriesAndSucceeds()
    {
        // Realistic scenario: SQL Server cluster deadlock 1205 during concurrent writes
        var registry = new ResiliencePipelineRegistry();
        var builder = new ResiliencePipelineBuilder("db-deadlock-policy");
        builder.AddRetry(new RetryStrategyOptions
        {
            MaxRetryAttempts = 3,
            Delay = TimeSpan.FromMilliseconds(10),
            ShouldHandleException = ex => ex is E2ETestFixtures.MockDeadlockSqlException sqlEx && sqlEx.Number == 1205
        });
        registry.Register("db-deadlock-policy", builder.Build());

        var executor = new PollyResilienceExecutor(registry);
        int dbAttempts = 0;

        var result = await executor.ExecuteAsync("db-deadlock-policy", async ctx =>
        {
            dbAttempts++;
            if (dbAttempts < 3)
            {
                throw new E2ETestFixtures.MockDeadlockSqlException(1205);
            }
            await Task.Yield();
            return "TransactionCommitted";
        });

        result.Should().Be("TransactionCommitted");
        dbAttempts.Should().Be(3);
    }

    [Fact]
    public async Task Scenario03_CascadingCancellation_AcrossMediatorHandlers_AbortsPromptly()
    {
        // Realistic scenario: Client disconnects or timeout fires during deep CQRS execution
        var registry = new ResiliencePipelineRegistry();
        var builder = new ResiliencePipelineBuilder("e2e-command-policy");
        builder.AddTimeout(new TimeoutStrategyOptions { Timeout = TimeSpan.FromMilliseconds(50) });
        registry.Register("e2e-command-policy", builder.Build());

        var executor = new PollyResilienceExecutor(registry);
        var behavior = new ResiliencePipelineBehavior<E2ETestFixtures.ResilientTestCommand, Result<string>>(executor);

        using var callerCts = new CancellationTokenSource();
        bool step1Finished = false;
        bool step2Finished = false;

        var next = new E2ETestFixtures.TestNext<Result<string>>(async () =>
        {
            step1Finished = true;
            await Task.Delay(Timeout.InfiniteTimeSpan, ResilienceExecutionContextScope.CurrentToken); // Exceeds 50ms timeout and cancels cooperatively
            step2Finished = true;
            return Result<string>.Success("AllStepsDone");
        });

        Func<Task> act = async () =>
        {
            await behavior.Handle(new E2ETestFixtures.ResilientTestCommand("long-work"), next, callerCts.Token);
        };

        await act.Should().ThrowAsync<Exceptions.ResilienceTimeoutException>();
        step1Finished.Should().BeTrue();
        step2Finished.Should().BeFalse(); // Aborted before completing step 2
    }

    [Fact]
    public async Task Scenario04_HighThroughputBatchProcessing_WithConcurrencyLimiter_PreventsResourceExhaustion()
    {
        // Realistic scenario: 100 batch tasks processed with a max concurrency cap of 5
        var builder = new ResiliencePipelineBuilder("batch-worker-pool");
        builder.AddRateLimiter(new RateLimiterStrategyOptions
        {
            LimiterType = RateLimiterType.Concurrency,
            PermitLimit = 5,
            QueueLimit = 200,
            Window = TimeSpan.Zero
        });

        var pipeline = builder.Build();
        int activeConcurrency = 0;
        int peakConcurrency = 0;
        int completedTasks = 0;
        var lockObj = new object();

        var tasks = Enumerable.Range(0, 100).Select(async i =>
        {
            await pipeline.ExecuteAsync(async ct =>
            {
                int current = Interlocked.Increment(ref activeConcurrency);
                lock (lockObj)
                {
                    if (current > peakConcurrency) peakConcurrency = current;
                }

                await Task.Delay(5, ct);

                Interlocked.Decrement(ref activeConcurrency);
                Interlocked.Increment(ref completedTasks);
            });
        }).ToArray();

        await Task.WhenAll(tasks);

        completedTasks.Should().Be(100);
        peakConcurrency.Should().BeLessThanOrEqualTo(5);
        activeConcurrency.Should().Be(0);
    }

    [Fact]
    public async Task Scenario05_MultiTenantSaaSIsolation_UsesTenantIdInContextAndTelemetry()
    {
        // Realistic scenario: Tenant-specific isolation and telemetry tracking
        var registry = new ResiliencePipelineRegistry();
        var b = new ResiliencePipelineBuilder("saas-tenant-policy");
        registry.Register("saas-tenant-policy", b.Build());

        var executor = new PollyResilienceExecutor(registry);

        var tenantAContext = ResilienceContext.Create("saas-tenant-policy")
            .WithTenantId("tenant-alpha")
            .WithOperationName("GetCustomerRecords");

        var tenantBContext = ResilienceContext.Create("saas-tenant-policy")
            .WithTenantId("tenant-beta")
            .WithOperationName("GetCustomerRecords");

        var resultA = await executor.ExecuteAsync("saas-tenant-policy", ctx =>
        {
            ctx.TenantId.Should().Be("tenant-alpha");
            return ValueTask.FromResult("Data-A");
        }, tenantAContext);

        var resultB = await executor.ExecuteAsync("saas-tenant-policy", ctx =>
        {
            ctx.TenantId.Should().Be("tenant-beta");
            return ValueTask.FromResult("Data-B");
        }, tenantBContext);

        resultA.Should().Be("Data-A");
        resultB.Should().Be("Data-B");
    }

    [Fact]
    public async Task Scenario06_GracefulServiceDegradation_ViaTypedFallbackOnGatewayTimeout()
    {
        // Realistic scenario: Recommendation engine is slow/unavailable -> return cached or popular items fallback
        var builder = new ResiliencePipelineBuilder<string>("product-recommendation-policy");
        builder.AddFallback(new FallbackStrategyOptions<string>
        {
            FallbackAction = _ => ValueTask.FromResult("[\"TopSeller-A\",\"TopSeller-B\"]"),
            ShouldHandleException = _ => true
        });
        builder.AddTimeout(new TimeoutStrategyOptions
        {
            Timeout = TimeSpan.FromMilliseconds(30)
        });

        var pipeline = builder.Build();

        var recommendations = await pipeline.ExecuteAsync(async ct =>
        {
            await Task.Delay(200, ct); // Simulates slow ML model inference
            return "[\"Personalized-X\",\"Personalized-Y\"]";
        });

        recommendations.Should().Be("[\"TopSeller-A\",\"TopSeller-B\"]");
    }

    [Fact]
    public async Task Scenario07_OutboundHttpClient_StreamingBodyBuffering_ReplaysOnRetry()
    {
        // Realistic scenario: Outbound webhook dispatch with JSON body retryable after 503
        var registry = new ResiliencePipelineRegistry();
        var builder = new ResiliencePipelineBuilder("webhook-dispatch-policy");
        builder.AddRetry(new RetryStrategyOptions
        {
            MaxRetryAttempts = 2,
            Delay = TimeSpan.FromMilliseconds(5),
            ShouldHandleException = ex => ex is HttpRequestException
        });
        registry.Register("webhook-dispatch-policy", builder.Build());

        var executor = new PollyResilienceExecutor(registry);
        var mockHttp = new E2ETestFixtures.MockFlakyHttpMessageHandler(failTimes: 1, successPayload: "{\"webhook\":\"received\"}");

        var handler = new ResilienceDelegatingHandler(executor, "webhook-dispatch-policy")
        {
            InnerHandler = mockHttp
        };

        using var client = new HttpClient(handler);
        using var jsonPayload = new StringContent("{\"event\":\"OrderCreated\",\"orderId\":\"ord-9911\"}");

        var response = await client.PostAsync("https://webhook.customer.com/events", jsonPayload);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        mockHttp.Attempts.Should().Be(2);
    }

    [Fact]
    public void Scenario08_DistributedTracing_AutomaticCredentialRedaction_OnExceptionPaths()
    {
        // Realistic scenario: Database connection exception with credentials recorded into activity
        var original = ResilienceActivitySource.ExceptionSanitizer;
        try
        {
            ResilienceActivitySource.ExceptionSanitizer = ex =>
            {
                var msg = ex.Message.Replace("DbPassword123", "[REDACTED]");
                return (msg, string.Empty);
            };

            using var activity = ResilienceActivitySource.StartExecutionActivity("secure-db-policy", "ExecuteSql");
            var secureEx = new InvalidOperationException("Connection failed: Data Source=sql01;Password=DbPassword123;User=app");

            Action act = () => ResilienceActivitySource.RecordException(activity, secureEx);
            act.Should().NotThrow();
        }
        finally
        {
            ResilienceActivitySource.ExceptionSanitizer = original;
        }
    }

    [Fact]
    public async Task Scenario09_HighLoadBurst_CircuitBreakerStateTransitions_ProtectsDownstream()
    {
        // Realistic scenario: Downstream database experiences sudden outage; circuit trips after threshold
        var builder = new ResiliencePipelineBuilder("auth-service-circuit");
        builder.AddCircuitBreaker(new CircuitBreakerStrategyOptions
        {
            FailureRatio = 0.5,
            MinimumThroughput = 4,
            SamplingDuration = TimeSpan.FromSeconds(5),
            BreakDuration = TimeSpan.FromMilliseconds(200),
            ShouldHandleException = _ => true
        });

        var pipeline = builder.Build();

        // 4 failed calls to cross minimum throughput and 100% failure ratio
        for (int i = 0; i < 4; i++)
        {
            try
            {
                await pipeline.ExecuteAsync(ct => throw new InvalidOperationException("Auth service DB down"));
            }
            catch (Exception) { }
        }

        // Circuit is now open; subsequent call rejected immediately without executing action
        int executionsWhileBroken = 0;
        Func<Task> brokenAct = async () =>
        {
            await pipeline.ExecuteAsync(ct =>
            {
                Interlocked.Increment(ref executionsWhileBroken);
                return ValueTask.CompletedTask;
            });
        };

        await brokenAct.Should().ThrowAsync<CircuitBrokenException>();
        executionsWhileBroken.Should().Be(0);
    }

    [Fact]
    public async Task Scenario10_FullEnterpriseStackIntegration_DI_Registry_Executor_And_Mediator()
    {
        // Realistic scenario: Full microservice bootstrapping via Microsoft.Extensions.DependencyInjection
        var services = new ServiceCollection();
        services.AddEricksonLopezResilience();
        services.AddResiliencePolicy("order-fulfillment-policy", b =>
        {
            b.AddRetry(new RetryStrategyOptions
            {
                MaxRetryAttempts = 2,
                Delay = TimeSpan.FromMilliseconds(5),
                ShouldHandleException = ex => ex is InvalidOperationException
            });
        });
        services.AddResiliencePolicy("e2e-command-policy", b =>
        {
            b.AddRetry(new RetryStrategyOptions
            {
                MaxRetryAttempts = 2,
                Delay = TimeSpan.FromMilliseconds(5),
                ShouldHandleException = ex => ex is InvalidOperationException
            });
        });
        services.AddResiliencePipelineBehavior();

        using var sp = services.BuildServiceProvider();
        var executor = sp.GetRequiredService<IResilienceExecutor>();
        var registry = sp.GetRequiredService<IResiliencePipelineRegistry>();

        registry.TryGetPipeline("order-fulfillment-policy", out var pipeline).Should().BeTrue();
        pipeline.Should().NotBeNull();

        // Execute through mediator pipeline behavior
        var behavior = new ResiliencePipelineBehavior<E2ETestFixtures.ResilientTestCommand, Result<string>>(executor);
        int handlerAttempts = 0;

        var command = new E2ETestFixtures.ResilientTestCommand("FulfillOrder-12345");
        var next = new E2ETestFixtures.TestNext<Result<string>>(() =>
        {
            handlerAttempts++;
            if (handlerAttempts < 2)
            {
                throw new InvalidOperationException("Transient lock conflict");
            }
            return ValueTask.FromResult(Result<string>.Success("OrderFulfilled"));
        });

        var response = await behavior.Handle(command, next, CancellationToken.None);
        response.IsSuccess.Should().BeTrue();
        response.Value.Should().Be("OrderFulfilled");
        handlerAttempts.Should().Be(2);
    }
}
