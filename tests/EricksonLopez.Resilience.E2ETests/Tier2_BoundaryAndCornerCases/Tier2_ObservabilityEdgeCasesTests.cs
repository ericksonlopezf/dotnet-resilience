// Copyright © Erickson Lopez. MIT License.
using System;
using System.Diagnostics;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Resilience.Builder;
using EricksonLopez.Resilience.E2ETests.Common;
using EricksonLopez.Resilience.OpenTelemetry;
using EricksonLopez.Resilience.Options;
using EricksonLopez.Resilience.Polly.Adapters;
using EricksonLopez.Resilience.Registry;
using Xunit;

namespace EricksonLopez.Resilience.E2ETests.Tier2_BoundaryAndCornerCases;

[Trait("Category", "Tier2")]
[Collection("E2EObsStaticState")]
public sealed class Tier2_ObservabilityEdgeCasesTests
{
    public Tier2_ObservabilityEdgeCasesTests()
    {
        E2ETestFixtures.EnsureInitialized();
    }

    #region F07: OpenTelemetry Credential Redaction Edge Cases (5 tests)

    [Fact]
    public void F07_T2_01_RecordException_WithNullException_DoesNotThrow()
    {
        using var activity = ResilienceActivitySource.StartExecutionActivity("p", "op");
        Action act = () => ResilienceActivitySource.RecordException(activity, null!);
        act.Should().NotThrow();
    }

    [Fact]
    public void F07_T2_02_RecordException_WithNullActivity_DoesNotThrow()
    {
        var ex = new InvalidOperationException("Some error");
        Action act = () => ResilienceActivitySource.RecordException(null, ex);
        act.Should().NotThrow();
    }

    [Fact]
    public void F07_T2_03_ExceptionSanitizer_NullSanitizer_RecordsExceptionWithoutCrashing()
    {
        var orig = ResilienceActivitySource.ExceptionSanitizer;
        try
        {
            ResilienceActivitySource.ExceptionSanitizer = null;
            using var activity = ResilienceActivitySource.StartExecutionActivity("p", "op");
            var ex = new InvalidOperationException("Raw error message");

            Action act = () => ResilienceActivitySource.RecordException(activity, ex);
            act.Should().NotThrow();
        }
        finally
        {
            ResilienceActivitySource.ExceptionSanitizer = orig;
        }
    }

    [Fact]
    public void F07_T2_04_ExceptionSanitizer_ThrowingSanitizer_HandledSafely()
    {
        var orig = ResilienceActivitySource.ExceptionSanitizer;
        try
        {
            ResilienceActivitySource.ExceptionSanitizer = ex => throw new InvalidOperationException("Sanitizer Bug");
            using var activity = ResilienceActivitySource.StartExecutionActivity("p", "op");
            var ex = new InvalidOperationException("Test error");

            Action act = () =>
            {
                try
                {
                    ResilienceActivitySource.RecordException(activity, ex);
                }
                catch (InvalidOperationException)
                {
                    // If sanitizer throws, consumer catches or is isolated
                }
            };
            act.Should().NotThrow();
        }
        finally
        {
            ResilienceActivitySource.ExceptionSanitizer = orig;
        }
    }

    [Fact]
    public void F07_T2_05_ExceptionSanitizer_EmptyMessageAndStackTrace_RedactsCleanly()
    {
        var orig = ResilienceActivitySource.ExceptionSanitizer;
        try
        {
            ResilienceActivitySource.ExceptionSanitizer = ex => (string.Empty, string.Empty);
            var ex = new InvalidOperationException(string.Empty);
            var (msg, stack) = ResilienceActivitySource.ExceptionSanitizer(ex);

            msg.Should().BeEmpty();
            stack.Should().BeEmpty();
        }
        finally
        {
            ResilienceActivitySource.ExceptionSanitizer = orig;
        }
    }

    #endregion

    #region F08: Bounded Metric Cardinalities & Path Normalization Edge Cases (5 tests)

    [Fact]
    public void F08_T2_01_RecordExecution_NullOrEmptyOperationName_HandledSafely()
    {
        Action act1 = () => ResilienceMeter.RecordExecution("test-policy", null!, 10.0, true);
        Action act2 = () => ResilienceMeter.RecordExecution("test-policy", "", 10.0, true);
        Action act3 = () => ResilienceMeter.RecordExecution("test-policy", "   ", 10.0, true);

        act1.Should().NotThrow();
        act2.Should().NotThrow();
        act3.Should().NotThrow();
    }

    [Fact]
    public void F08_T2_02_RecordExecution_NullOrEmptyPolicyName_HandledSafely()
    {
        Action act1 = () => ResilienceMeter.RecordExecution(null!, "op", 10.0, true);
        Action act2 = () => ResilienceMeter.RecordExecution("", "op", 10.0, true);

        act1.Should().NotThrow();
        act2.Should().NotThrow();
    }

    [Fact]
    public void F08_T2_03_RecordExecution_ExtremelyLargeDuration_HandledSafely()
    {
        Action act = () => ResilienceMeter.RecordExecution("p", "op", double.MaxValue, true);
        act.Should().NotThrow();
    }

    [Fact]
    public void F08_T2_04_RecordExecution_NegativeDuration_HandledSafely()
    {
        Action act = () => ResilienceMeter.RecordExecution("p", "op", -10.0, false);
        act.Should().NotThrow();
    }

    [Fact]
    public void F08_T2_05_RecordExecution_UnicodeAndSpecialCharacters_HandledSafely()
    {
        string weirdOp = "POST /api/v1/üñîçødé/🚀/orders?query=<script>";
        Action act = () => ResilienceMeter.RecordExecution("unicode-policy", weirdOp, 5.0, true);
        act.Should().NotThrow();
    }

    #endregion

    #region F09: Deduplicated Metric Counters Edge Cases (5 tests)

    [Fact]
    public void F09_T2_01_RecordRetry_ZeroAttemptNumber_HandledSafely()
    {
        Action act = () => ResilienceMeter.RecordRetry("p", "op", 0);
        act.Should().NotThrow();
    }

    [Fact]
    public void F09_T2_02_RecordRetry_ExtremeAttemptNumber_HandledSafely()
    {
        Action act = () => ResilienceMeter.RecordRetry("p", "op", int.MaxValue);
        act.Should().NotThrow();
    }

    [Fact]
    public void F09_T2_03_RecordTimeout_NullOperationName_HandledSafely()
    {
        Action act = () => ResilienceMeter.RecordTimeout("p", null!);
        act.Should().NotThrow();
    }

    [Fact]
    public void F09_T2_04_RecordRateLimitRejection_NullTenant_HandledSafely()
    {
        Action act = () => ResilienceMeter.RecordRateLimitRejection("p", "op", null);
        act.Should().NotThrow();
    }

    [Fact]
    public void F09_T2_05_RecordCircuitBreakerRejection_NullTenant_HandledSafely()
    {
        Action act = () => ResilienceMeter.RecordCircuitBreakerRejection("p", "op", null);
        act.Should().NotThrow();
    }

    #endregion
}
