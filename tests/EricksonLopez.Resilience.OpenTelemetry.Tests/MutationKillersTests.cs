// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Resilience.OpenTelemetry;
using EricksonLopez.Resilience.OpenTelemetry.Extensions;
using EricksonLopez.Resilience.Options;
using Xunit;

namespace EricksonLopez.Resilience.OpenTelemetry.Tests;

[Collection("OpenTelemetryTests")]
public sealed class MutationKillersTests
{
    [Fact]
    public void SanitizeString_And_Payloads_And_ExceptionSanitizer_EnforceExactReplacementAndBoundaries()
    {
        // Exact [REDACTED] replacement tokens across all 4 regex patterns
        ResilienceActivitySource.SanitizeString("https://admin:SuperSecret123@db.internal:5432/app")
            .Should().Be("https://admin:[REDACTED]@db.internal:5432/app");
        ResilienceActivitySource.SanitizeString("Authorization: Bearer tok_abc123456")
            .Should().Be("Authorization: Bearer [REDACTED]");
        ResilienceActivitySource.SanitizeString("Password=MyDbPass99;User=sa")
            .Should().Contain("[REDACTED]").And.NotContain("MyDbPass99");
        ResilienceActivitySource.SanitizeString("https://api.example.com/v1?api_key=key_999&ok=1")
            .Should().Contain("api_key=[REDACTED]").And.NotContain("key_999");

        using var listener = new ActivityListener
        {
            ShouldListenTo = s => s.Name == ResilienceActivitySource.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded
        };
        ActivitySource.AddActivityListener(listener);

        var prevEnrich = ResilienceActivitySource.EnrichWithPayload;
        var prevSanitizer = ResilienceActivitySource.ExceptionSanitizer;
        try
        {
            ResilienceActivitySource.EnrichWithPayload = true;
            using var act = ResilienceActivitySource.StartExecutionActivity("p", "op");
            act.Should().NotBeNull();

            // maxPayloadLength == 0 must return early without setting tag (kills maxPayloadLength < 0 mutant)
            ResilienceActivitySource.AttachRequestPayload(act, "hello", maxPayloadLength: 0);
            act!.GetTagItem("resilience.payload.request").Should().BeNull();
            ResilienceActivitySource.AttachResponsePayload(act, "world", maxPayloadLength: 0);
            act.GetTagItem("resilience.payload.response").Should().BeNull();

            // Exact length boundary (sanitized.Length == maxPayloadLength)
            ResilienceActivitySource.AttachRequestPayload(act, "12345", maxPayloadLength: 5);
            act.GetTagItem("resilience.payload.request").Should().Be("12345");
            ResilienceActivitySource.AttachResponsePayload(act, "67890", maxPayloadLength: 5);
            act.GetTagItem("resilience.payload.response").Should().Be("67890");

            // Custom ExceptionSanitizer returning unredacted secret MUST still be scrubbed by SanitizeString (kills ReferenceEquals negation mutant!)
            ResilienceActivitySource.ExceptionSanitizer = _ => ("Authorization: Bearer leaked_by_custom_sanitizer", "Password=leaked_stack_pwd");
            ResilienceActivitySource.RecordException(act, new InvalidOperationException("orig"));
            var evt = act.Events.Last();
            var recordedMsg = evt.Tags.First(t => t.Key == "exception.message").Value as string;
            var recordedStack = evt.Tags.First(t => t.Key == "exception.stacktrace").Value as string;
            recordedMsg.Should().Contain("[REDACTED]").And.NotContain("leaked_by_custom_sanitizer");
            recordedStack.Should().Contain("[REDACTED]").And.NotContain("leaked_stack_pwd");
        }
        finally
        {
            ResilienceActivitySource.EnrichWithPayload = prevEnrich;
            ResilienceActivitySource.ExceptionSanitizer = prevSanitizer;
        }
    }

    [Fact]
    public void ResilienceMeter_MaxLengthBoundaries_LeadingQueryStrip_BlankPolicyFallback_AndDisabledZeroAllocFastPath()
    {
        var prevMax = ResilienceMeter.MaxOperationNameLength;
        try
        {
            // value == 0 and negative values must clamp to 64 (kills value >= 0 and true?value:64 mutants)
            ResilienceMeter.MaxOperationNameLength = 0;
            ResilienceMeter.MaxOperationNameLength.Should().Be(64);
            ResilienceMeter.MaxOperationNameLength = -5;
            ResilienceMeter.MaxOperationNameLength.Should().Be(64);

            // queryIndex == 0 ("?secret=1") must strip query at index 0 (kills queryIndex > 0 mutant)
            ResilienceMeter.NormalizeOperationName("?secret=1").Should().BeEmpty();

            // Exact length == maxLength boundary
            ResilienceMeter.MaxOperationNameLength = 6;
            ResilienceMeter.NormalizeOperationName("ABCDEF").Should().Be("ABCDEF");
            ResilienceMeter.NormalizeOperationName("ABCDEFG").Should().Be("ABCDEF");
        }
        finally
        {
            ResilienceMeter.MaxOperationNameLength = prevMax;
        }

        // 1. Disabled fast-path (0 MeterListeners active): calling all 6 Record* methods with an unnormalized GUID/query string
        // must return BEFORE NormalizeOperationName allocates strings on the heap!
        var complexOp = "GET /orders/550e8400-e29b-41d4-a716-446655440000/items/9999?token=abc";
        ResilienceMeter.RecordExecution("p", complexOp, 1.0, true);
        ResilienceMeter.RecordRetry("p", complexOp, 1);
        ResilienceMeter.RecordCircuitStateChange("p", CircuitBreakerState.Open);
        ResilienceMeter.RecordTimeout("p", complexOp);
        ResilienceMeter.RecordRateLimitRejection("p", complexOp);
        ResilienceMeter.RecordCircuitBreakerRejection("p", complexOp);

        var before = GC.GetAllocatedBytesForCurrentThread();
        ResilienceMeter.RecordExecution("   ", complexOp, 1.5, true, "t1");
        ResilienceMeter.RecordRetry("   ", complexOp, 1, "t1");
        ResilienceMeter.RecordCircuitStateChange("   ", CircuitBreakerState.Open, "t1");
        ResilienceMeter.RecordTimeout("   ", complexOp, "t1");
        ResilienceMeter.RecordRateLimitRejection("   ", complexOp, "t1");
        ResilienceMeter.RecordCircuitBreakerRejection("   ", complexOp, "t1");
        var after = GC.GetAllocatedBytesForCurrentThread();
        (after - before).Should().Be(0);

        // 2. Enabled path with whitespace policyName -> must emit "resilience.policy" == "unspecified" across all 6 instruments!
        var observedPolicies = new List<(string Instrument, string? Policy)>();
        using var meterListener = new MeterListener();
        meterListener.InstrumentPublished = (inst, l) =>
        {
            if (inst.Meter.Name == ResilienceMeter.MeterName)
            {
                l.EnableMeasurementEvents(inst);
            }
        };
        meterListener.SetMeasurementEventCallback<double>((inst, _, tags, _) =>
        {
            foreach (var kv in tags)
            {
                if (kv.Key == "resilience.policy") observedPolicies.Add((inst.Name, kv.Value as string));
            }
        });
        meterListener.SetMeasurementEventCallback<long>((inst, _, tags, _) =>
        {
            foreach (var kv in tags)
            {
                if (kv.Key == "resilience.policy") observedPolicies.Add((inst.Name, kv.Value as string));
            }
        });
        meterListener.Start();

        ResilienceMeter.RecordExecution("   ", "op", 2.0, true);
        ResilienceMeter.RecordRetry("   ", "op", 1);
        ResilienceMeter.RecordCircuitStateChange("   ", CircuitBreakerState.Open);
        ResilienceMeter.RecordTimeout("   ", "op");
        ResilienceMeter.RecordRateLimitRejection("   ", "op");
        ResilienceMeter.RecordCircuitBreakerRejection("   ", "op");

        observedPolicies.Should().HaveCount(6);
        observedPolicies.Select(x => x.Policy).Should().OnlyContain(p => p == "unspecified");
    }

    [Fact]
    public async Task WithTelemetry_CircuitBreaker_RecordsActualContextState()
    {
        string? observedCbState = null;
        using var cbStateListener = new MeterListener();
        cbStateListener.InstrumentPublished = (inst, l) =>
        {
            if (inst.Meter.Name == ResilienceMeter.MeterName && inst.Name == "resilience.circuit_breaker.state_changes")
                l.EnableMeasurementEvents(inst);
        };
        cbStateListener.SetMeasurementEventCallback<long>((_, _, tags, _) =>
        {
            foreach (var t in tags)
                if (t.Key == "resilience.circuit.state") observedCbState = t.Value?.ToString();
        });
        cbStateListener.Start();
        var cbOpts = new CircuitBreakerStrategyOptions { Name = "cb-iso" }.WithTelemetry();
        await cbOpts.OnCircuitOpened!(new CircuitBreakerStateContext(null, CircuitBreakerState.Isolated));
        observedCbState.Should().Be("Isolated");
    }
}
