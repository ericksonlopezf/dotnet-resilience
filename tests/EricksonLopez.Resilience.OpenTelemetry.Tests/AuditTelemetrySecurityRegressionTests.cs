// Copyright © Erickson Lopez. MIT License.
using System.Collections.Generic;
using System.Diagnostics;
using AwesomeAssertions;
using EricksonLopez.Resilience.OpenTelemetry;
using Xunit;

namespace EricksonLopez.Resilience.OpenTelemetry.Tests;

[Collection("OpenTelemetryTests")]
public sealed class AuditTelemetrySecurityRegressionTests
{
    [Fact]
    public void Inv23_SanitizeString_RedactsJsonQuotedUrlUserInfoAndCloudKeys()
    {
        var raw = """
            POST https://admin:UltraSecretPass123!@payments.internal/v1/charge
            {"password": "MyJsonPassword!", "apiKey": "sk_live_99887766"}
            ConnectionString: Server=tcp:sql.db;Password="QuotedSqlSecret!";AccountKey=YWJjZGVmMTIzNDU2Nzg5MA==;SharedAccessKey=xyz987secret==
            """;

        var sanitized = ResilienceActivitySource.SanitizeString(raw);

        sanitized.Should().NotContain("UltraSecretPass123!");
        sanitized.Should().NotContain("MyJsonPassword!");
        sanitized.Should().NotContain("sk_live_99887766");
        sanitized.Should().NotContain("QuotedSqlSecret!");
        sanitized.Should().NotContain("YWJjZGVmMTIzNDU2Nzg5MA==");
        sanitized.Should().NotContain("xyz987secret==");
    }

    [Fact]
    public void Inv23_AttachPayloads_SanitizesCredentialsAndHandlesZeroOrNegativeLength()
    {
        var activities = new List<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = s => s.Name == ResilienceActivitySource.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStarted = a => activities.Add(a)
        };
        ActivitySource.AddActivityListener(listener);

        var original = ResilienceActivitySource.EnrichWithPayload;
        try
        {
            ResilienceActivitySource.EnrichWithPayload = true;
            using var activity = ResilienceActivitySource.StartExecutionActivity("sec-policy", "charge");
            activity.Should().NotBeNull();

            ResilienceActivitySource.AttachRequestPayload(activity, """{"password":"PlaintextRequestSecret"}""", maxPayloadLength: 512);
            ResilienceActivitySource.AttachResponsePayload(activity, "Authorization: Bearer super.jwt.secret", maxPayloadLength: 512);

            var reqTag = activity!.GetTagItem("resilience.payload.request")?.ToString();
            var respTag = activity.GetTagItem("resilience.payload.response")?.ToString();

            reqTag.Should().NotBeNull();
            reqTag.Should().NotContain("PlaintextRequestSecret");
            respTag.Should().NotBeNull();
            respTag.Should().NotContain("super.jwt.secret");

            var negAct = () => ResilienceActivitySource.AttachRequestPayload(activity, "abc", maxPayloadLength: -5);
            negAct.Should().NotThrow();

            ResilienceActivitySource.AttachResponsePayload(activity, "abc", maxPayloadLength: 0);
            ResilienceActivitySource.AttachRequestPayload(null, "abc", maxPayloadLength: 10);
            ResilienceActivitySource.AttachResponsePayload(null, "abc", maxPayloadLength: 10);
            ResilienceActivitySource.AttachRequestPayload(activity, "", maxPayloadLength: 10);
            ResilienceActivitySource.AttachResponsePayload(activity, null, maxPayloadLength: 10);
            ResilienceActivitySource.AttachRequestPayload(activity, "1234567890", maxPayloadLength: 4);
            activity.GetTagItem("resilience.payload.request")?.ToString().Should().Be("1234");
            ResilienceActivitySource.AttachResponsePayload(activity, "1234567890", maxPayloadLength: 4);
            activity.GetTagItem("resilience.payload.response")?.ToString().Should().Be("1234");

            ResilienceActivitySource.EnrichWithPayload = false;
            ResilienceActivitySource.AttachRequestPayload(activity, "ignored", maxPayloadLength: 10);
            ResilienceActivitySource.AttachResponsePayload(activity, "ignored", maxPayloadLength: 10);
        }
        finally
        {
            ResilienceActivitySource.EnrichWithPayload = original;
        }
    }

    [Fact]
    public void ResilienceMeter_AllRecordBranches_WithNullWhitespaceAndToggleCombinations_ExecuteCleanly()
    {
        var origTenant = ResilienceMeter.IncludeTenantIdTag;
        var origOp = ResilienceMeter.IncludeOperationNameTag;
        var origLen = ResilienceMeter.MaxOperationNameLength;

        try
        {
            // Zero-listener fast path (instrument.Enabled == false)
            ResilienceMeter.RecordExecution("p", "op", 1.2, true, "t1");
            ResilienceMeter.RecordRetry("p", "op", 1, "t1");
            ResilienceMeter.RecordCircuitStateChange("p", Options.CircuitBreakerState.Open, "t1");
            ResilienceMeter.RecordTimeout("p", "op", "t1");
            ResilienceMeter.RecordRateLimitRejection("p", "op", "t1");
            ResilienceMeter.RecordCircuitBreakerRejection("p", "op", "t1");

            using var meterListener = new System.Diagnostics.Metrics.MeterListener
            {
                InstrumentPublished = (instrument, listener) =>
                {
                    if (instrument.Meter.Name == ResilienceMeter.MeterName)
                    {
                        listener.EnableMeasurementEvents(instrument);
                    }
                }
            };
            meterListener.Start();

            foreach (var includeOp in new[] { true, false })
            {
                foreach (var includeTenant in new[] { true, false })
                {
                    ResilienceMeter.IncludeOperationNameTag = includeOp;
                    ResilienceMeter.IncludeTenantIdTag = includeTenant;

                    foreach (var policy in new[] { "valid-pol", "   " })
                    {
                        foreach (var tenant in new string?[] { "tenant-a", null, "" })
                        {
                            ResilienceMeter.RecordExecution(policy, "   ", 5.0, true, tenant);
                            ResilienceMeter.RecordExecution(policy, "GET /orders/42", 5.0, false, tenant);
                            ResilienceMeter.RecordRetry(policy, "   ", 1, tenant);
                            ResilienceMeter.RecordCircuitStateChange(policy, Options.CircuitBreakerState.Open, tenant);
                            ResilienceMeter.RecordTimeout(policy, "   ", tenant);
                            ResilienceMeter.RecordRateLimitRejection(policy, "   ", tenant);
                            ResilienceMeter.RecordCircuitBreakerRejection(policy, "   ", tenant);
                        }
                    }
                }
            }

            ResilienceMeter.MaxOperationNameLength = 32;
            ResilienceMeter.MaxOperationNameLength.Should().Be(32);
        }
        finally
        {
            ResilienceMeter.IncludeTenantIdTag = origTenant;
            ResilienceMeter.IncludeOperationNameTag = origOp;
            ResilienceMeter.MaxOperationNameLength = origLen;
        }
    }

    [Fact]
    public void ResilienceActivitySource_DefaultSanitizeAndStartActivityNullWhitespaceBranches_ExecuteCleanly()
    {
        var nullTuple = ResilienceActivitySource.DefaultSanitize(null!);
        nullTuple.Message.Should().BeEmpty();
        nullTuple.StackTrace.Should().BeNull();

        ResilienceActivitySource.SanitizeString(null).Should().BeNull();
        ResilienceActivitySource.SanitizeString(string.Empty).Should().BeEmpty();

        using var listener = new ActivityListener
        {
            ShouldListenTo = s => s.Name == ResilienceActivitySource.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData
        };
        ActivitySource.AddActivityListener(listener);

        using var activity = ResilienceActivitySource.StartExecutionActivity("   ", "   ", null, "");
        activity.Should().NotBeNull();
        activity!.GetTagItem("resilience.policy").Should().Be("unspecified");
        activity.GetTagItem("resilience.operation").Should().Be("unspecified");
    }
}
