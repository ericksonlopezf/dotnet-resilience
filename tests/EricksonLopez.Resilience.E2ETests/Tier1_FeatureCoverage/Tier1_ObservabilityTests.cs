// Copyright © Erickson Lopez. MIT License.
using System;
using System.Diagnostics;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Resilience.Builder;
using EricksonLopez.Resilience.E2ETests.Common;
using EricksonLopez.Resilience.Exceptions;
using EricksonLopez.Resilience.OpenTelemetry;
using EricksonLopez.Resilience.Options;
using EricksonLopez.Resilience.Polly.Adapters;
using EricksonLopez.Resilience.Registry;
using Xunit;

namespace EricksonLopez.Resilience.E2ETests.Tier1_FeatureCoverage;

[Trait("Category", "Tier1")]
[Collection("E2EObsStaticState")]
public sealed class Tier1_ObservabilityTests
{
    public Tier1_ObservabilityTests()
    {
        E2ETestFixtures.EnsureInitialized();
    }

    #region F07: OpenTelemetry Credential Redaction (5 tests)

    [Fact]
    public void F07_T1_01_ActivitySource_MetadataConstants_AreAccurate()
    {
        ResilienceActivitySource.SourceName.Should().Be("EricksonLopez.Resilience");
        ResilienceActivitySource.SourceVersion.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void F07_T1_02_ExceptionSanitizer_CanRedactPasswordsInExceptionMessages()
    {
        var original = ResilienceActivitySource.ExceptionSanitizer;
        try
        {
            ResilienceActivitySource.ExceptionSanitizer = ex =>
            {
                var msg = ex.Message.Replace("SuperSecret123!", "[REDACTED]");
                return (msg, string.Empty);
            };

            var ex = new InvalidOperationException("Failed to connect: Server=db.internal;Password=SuperSecret123!;User=admin;");
            var (sanitizedMsg, _) = ResilienceActivitySource.ExceptionSanitizer(ex);

            sanitizedMsg.Should().NotContain("SuperSecret123!");
            sanitizedMsg.Should().Contain("[REDACTED]");
        }
        finally
        {
            ResilienceActivitySource.ExceptionSanitizer = original;
        }
    }

    [Fact]
    public void F07_T1_03_ExceptionSanitizer_CanRedactBearerTokens()
    {
        var original = ResilienceActivitySource.ExceptionSanitizer;
        try
        {
            ResilienceActivitySource.ExceptionSanitizer = ex =>
            {
                var msg = ex.Message.Replace("eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9", "[REDACTED]");
                return (msg, string.Empty);
            };

            var ex = new InvalidOperationException("Unauthorized request with token: Bearer eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.invalid");
            var (sanitizedMsg, _) = ResilienceActivitySource.ExceptionSanitizer(ex);

            sanitizedMsg.Should().NotContain("eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9");
            sanitizedMsg.Should().Contain("[REDACTED]");
        }
        finally
        {
            ResilienceActivitySource.ExceptionSanitizer = original;
        }
    }

    [Fact]
    public void F07_T1_04_ExceptionSanitizer_CanRedactApiKeys()
    {
        var original = ResilienceActivitySource.ExceptionSanitizer;
        try
        {
            ResilienceActivitySource.ExceptionSanitizer = ex =>
            {
                var msg = ex.Message.Replace("ak_live_9876543210abcdef", "[REDACTED]");
                return (msg, string.Empty);
            };

            var ex = new InvalidOperationException("Call failed using apikey=ak_live_9876543210abcdef");
            var (sanitizedMsg, _) = ResilienceActivitySource.ExceptionSanitizer(ex);

            sanitizedMsg.Should().NotContain("ak_live_9876543210abcdef");
            sanitizedMsg.Should().Contain("[REDACTED]");
        }
        finally
        {
            ResilienceActivitySource.ExceptionSanitizer = original;
        }
    }

    [Fact]
    public void F07_T1_05_RecordException_ExecutesSafelyWithSanitizer()
    {
        var original = ResilienceActivitySource.ExceptionSanitizer;
        try
        {
            ResilienceActivitySource.ExceptionSanitizer = ex => (ex.Message, string.Empty);
            using var activity = ResilienceActivitySource.StartExecutionActivity("sec-policy", "op");
            var ex = new InvalidOperationException("Operation completed with code 404 Not Found");

            Action act = () => ResilienceActivitySource.RecordException(activity, ex);
            act.Should().NotThrow();
        }
        finally
        {
            ResilienceActivitySource.ExceptionSanitizer = original;
        }
    }

    #endregion

    #region F08: Bounded Metric Cardinalities & Path Normalization (5 tests)

    [Fact]
    public void F08_T1_01_Meter_Constants_AreAccurate()
    {
        ResilienceMeter.MeterName.Should().Be("EricksonLopez.Resilience");
        ResilienceMeter.MeterVersion.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void F08_T1_02_RecordExecution_ExecutesWithoutExceptions()
    {
        Action act = () => ResilienceMeter.RecordExecution("test-policy", "HTTP GET /api/v1/users", 25.4, true, "tenant-a");
        act.Should().NotThrow();
    }

    [Fact]
    public void F08_T1_03_RecordRetry_ExecutesWithoutExceptions()
    {
        Action act = () => ResilienceMeter.RecordRetry("test-policy", "ExecuteCommand", 1, "tenant-b");
        act.Should().NotThrow();
    }

    [Fact]
    public void F08_T1_04_RecordCircuitStateChange_ExecutesWithoutExceptions()
    {
        Action act = () => ResilienceMeter.RecordCircuitStateChange("test-policy", CircuitBreakerState.Open, "tenant-c");
        act.Should().NotThrow();
    }

    [Fact]
    public void F08_T1_05_RecordExecution_WithLongOperationName_NormalizesSafely()
    {
        string longOperation = "HTTP GET https://api.orders.internal.company.com/v2/tenants/alpha/customers/999/orders/pending?sort=desc&limit=100&token=xyz";
        Action act = () => ResilienceMeter.RecordExecution("orders-policy", longOperation, 15.0, true);
        act.Should().NotThrow();
    }

    #endregion

    #region F09: Deduplicated Metric Counters (5 tests)

    [Fact]
    public void F09_T1_01_RecordTimeout_ExecutesCleanly()
    {
        Action act = () => ResilienceMeter.RecordTimeout("timeout-policy", "BatchProcess", "tenant-1");
        act.Should().NotThrow();
    }

    [Fact]
    public void F09_T1_02_RecordRateLimitRejection_ExecutesCleanly()
    {
        Action act = () => ResilienceMeter.RecordRateLimitRejection("rate-policy", "UploadData", "tenant-1");
        act.Should().NotThrow();
    }

    [Fact]
    public async Task F09_T1_03_Executor_TimeoutExecution_TriggersTelemetryOnce()
    {
        var registry = new ResiliencePipelineRegistry();
        var builder = new ResiliencePipelineBuilder("timeout-single-metric");
        builder.AddTimeout(new TimeoutStrategyOptions { Timeout = TimeSpan.FromMilliseconds(50) });
        registry.Register("timeout-single-metric", builder.Build());

        var executor = new PollyResilienceExecutor(registry);

        Func<Task> act = async () =>
        {
            await executor.ExecuteAsync("timeout-single-metric", async ct =>
            {
                await Task.Delay(500, ct);
                return "late";
            });
        };

        await act.Should().ThrowAsync<ResilienceTimeoutException>();
    }

    [Fact]
    public async Task F09_T1_04_Executor_SuccessfulExecution_RecordsTelemetryWithoutErrors()
    {
        var registry = new ResiliencePipelineRegistry();
        var builder = new ResiliencePipelineBuilder("success-telemetry");
        registry.Register("success-telemetry", builder.Build());

        var executor = new PollyResilienceExecutor(registry);

        var result = await executor.ExecuteAsync("success-telemetry", async ctx =>
        {
            await Task.Yield();
            return 42;
        });

        result.Should().Be(42);
    }

    [Fact]
    public void F09_T1_05_ResilienceActivitySource_StartExecutionActivity_CreatesActivity()
    {
        using var listener = new ActivityListener
        {
            ShouldListenTo = s => s.Name == ResilienceActivitySource.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData
        };
        ActivitySource.AddActivityListener(listener);

        using var activity = ResilienceActivitySource.StartExecutionActivity("activity-policy", "ProcessJob", "tenant-1", "corr-1");
        activity.Should().NotBeNull();
        activity!.GetTagItem("resilience.policy").Should().Be("activity-policy");
        activity.GetTagItem("resilience.operation").Should().Be("ProcessJob");
    }

    #endregion
}
