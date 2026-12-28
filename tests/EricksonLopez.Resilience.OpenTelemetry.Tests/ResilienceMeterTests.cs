// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using System.Linq;
using AwesomeAssertions;
using EricksonLopez.Resilience.OpenTelemetry;
using EricksonLopez.Resilience.Options;
using Xunit;

namespace EricksonLopez.Resilience.OpenTelemetry.Tests;

[Collection("OpenTelemetryTests")]
public sealed class ResilienceMeterTests : IDisposable
{
    public ResilienceMeterTests()
    {
        ResilienceMeter.IncludeTenantIdTag = true;
    }

    public void Dispose()
    {
        ResilienceMeter.IncludeTenantIdTag = false;
    }

    private sealed class CapturedMeasurement<T>
    {
        public string InstrumentName { get; init; } = string.Empty;
        public T Value { get; init; } = default!;
        public Dictionary<string, object?> Tags { get; init; } = new();
    }

    [Fact]
    public void ResilienceMeter_WhenInspected_ExposesSemanticMeterAndVersion()
    {
        // Assert
        ResilienceMeter.MeterName.Should().Be("EricksonLopez.Resilience");
        ResilienceMeter.MeterVersion.Should().Be("3.0.0");
    }

    [Fact]
    public void ResilienceMeter_Instruments_ExposeSemanticUnitsAndDescriptions()
    {
        var instruments = new Dictionary<string, (string? Unit, string? Description)>();
        using var meterListener = new MeterListener();
        meterListener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == ResilienceMeter.MeterName)
            {
                instruments[instrument.Name] = (instrument.Unit, instrument.Description);
                listener.EnableMeasurementEvents(instrument);
            }
        };
        meterListener.Start();

        instruments.Should().ContainKey("resilience.execution.duration");
        instruments["resilience.execution.duration"].Should().Be(("ms", "Execution duration of resilient operations in milliseconds."));

        instruments.Should().ContainKey("resilience.retry.attempts");
        instruments["resilience.retry.attempts"].Should().Be(("{attempt}", "Number of retry attempts executed."));

        instruments.Should().ContainKey("resilience.circuit_breaker.state_changes");
        instruments["resilience.circuit_breaker.state_changes"].Should().Be(("{transition}", "Number of circuit breaker state transitions."));

        instruments.Should().ContainKey("resilience.timeout.rejections");
        instruments["resilience.timeout.rejections"].Should().Be(("{rejection}", "Number of operations terminated due to timeout."));

        instruments.Should().ContainKey("resilience.rate_limiter.rejections");
        instruments["resilience.rate_limiter.rejections"].Should().Be(("{rejection}", "Number of operations rejected due to rate limiting."));

        instruments.Should().ContainKey("resilience.circuit_breaker.rejections");
        instruments["resilience.circuit_breaker.rejections"].Should().Be(("{rejection}", "Number of operations rejected due to open circuit breaker."));
    }

    [Fact]
    public void RecordExecution_SuccessWithTenant_RecordsHistogramMeasurementAndTags()
    {
        // Arrange
        var captured = new List<CapturedMeasurement<double>>();
        using var meterListener = new MeterListener();
        meterListener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == ResilienceMeter.MeterName)
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        meterListener.SetMeasurementEventCallback<double>((instrument, measurement, tags, state) =>
        {
            var dict = new Dictionary<string, object?>();
            foreach (var tag in tags)
            {
                dict[tag.Key] = tag.Value;
            }
            captured.Add(new CapturedMeasurement<double>
            {
                InstrumentName = instrument.Name,
                Value = measurement,
                Tags = dict
            });
        });
        meterListener.Start();

        // Act
        ResilienceMeter.RecordExecution("payment-policy", "Charge", 150.5, isSuccess: true, tenantId: "tenant-A");

        // Assert
        meterListener.RecordObservableInstruments();
        var item = captured.FirstOrDefault(c => c.InstrumentName == "resilience.execution.duration" && Equals(c.Tags.GetValueOrDefault("resilience.policy"), "payment-policy"));
        item.Should().NotBeNull();
        item!.Value.Should().Be(150.5);
        item.Tags["resilience.policy"].Should().Be("payment-policy");
        item.Tags["resilience.operation"].Should().Be("Charge");
        item.Tags["resilience.status"].Should().Be("success");
        item.Tags["resilience.tenant_id"].Should().Be("tenant-A");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void RecordExecution_FailureWithoutTenant_RecordsHistogramMeasurementAndFailureStatus(string? tenantId)
    {
        // Arrange
        var captured = new List<CapturedMeasurement<double>>();
        using var meterListener = new MeterListener();
        meterListener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == ResilienceMeter.MeterName)
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        meterListener.SetMeasurementEventCallback<double>((instrument, measurement, tags, state) =>
        {
            var dict = new Dictionary<string, object?>();
            foreach (var tag in tags)
            {
                dict[tag.Key] = tag.Value;
            }
            captured.Add(new CapturedMeasurement<double>
            {
                InstrumentName = instrument.Name,
                Value = measurement,
                Tags = dict
            });
        });
        meterListener.Start();

        // Act
        ResilienceMeter.RecordExecution("order-policy", "PlaceOrder", 45.0, isSuccess: false, tenantId: tenantId);

        // Assert
        meterListener.RecordObservableInstruments();
        var item = captured.FirstOrDefault(c => c.InstrumentName == "resilience.execution.duration" && Equals(c.Tags.GetValueOrDefault("resilience.policy"), "order-policy"));
        item.Should().NotBeNull();
        item!.Value.Should().Be(45.0);
        item.Tags["resilience.policy"].Should().Be("order-policy");
        item.Tags["resilience.operation"].Should().Be("PlaceOrder");
        item.Tags["resilience.status"].Should().Be("failure");
        item.Tags.ContainsKey("resilience.tenant_id").Should().BeFalse();
    }

    [Theory]
    [InlineData("tenant-100", true)]
    [InlineData(null, false)]
    [InlineData("", false)]
    public void RecordRetry_WhenInvoked_RecordsCounterMeasurementAndTags(string? tenantId, bool hasTenantTag)
    {
        // Arrange
        var captured = new List<CapturedMeasurement<long>>();
        using var meterListener = new MeterListener();
        meterListener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == ResilienceMeter.MeterName)
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        meterListener.SetMeasurementEventCallback<long>((instrument, measurement, tags, state) =>
        {
            var dict = new Dictionary<string, object?>();
            foreach (var tag in tags)
            {
                dict[tag.Key] = tag.Value;
            }
            captured.Add(new CapturedMeasurement<long>
            {
                InstrumentName = instrument.Name,
                Value = measurement,
                Tags = dict
            });
        });
        meterListener.Start();

        // Act
        ResilienceMeter.RecordRetry("retry-policy", "ProcessMsg", attemptNumber: 3, tenantId: tenantId);

        // Assert
        meterListener.RecordObservableInstruments();
        var item = captured.FirstOrDefault(c => c.InstrumentName == "resilience.retry.attempts" && Equals(c.Tags.GetValueOrDefault("resilience.policy"), "retry-policy"));
        item.Should().NotBeNull();
        item!.Value.Should().Be(1);
        item.Tags["resilience.policy"].Should().Be("retry-policy");
        item.Tags["resilience.operation"].Should().Be("ProcessMsg");
        item.Tags["resilience.attempt"].Should().Be(3);

        if (hasTenantTag)
        {
            item.Tags["resilience.tenant_id"].Should().Be(tenantId);
        }
        else
        {
            item.Tags.ContainsKey("resilience.tenant_id").Should().BeFalse();
        }
    }

    [Theory]
    [InlineData(CircuitBreakerState.Open, "tenant-CB", true)]
    [InlineData(CircuitBreakerState.Closed, null, false)]
    [InlineData(CircuitBreakerState.HalfOpen, "", false)]
    public void RecordCircuitStateChange_WhenInvoked_RecordsCounterMeasurementAndTags(CircuitBreakerState state, string? tenantId, bool hasTenantTag)
    {
        // Arrange
        var captured = new List<CapturedMeasurement<long>>();
        using var meterListener = new MeterListener();
        meterListener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == ResilienceMeter.MeterName)
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        meterListener.SetMeasurementEventCallback<long>((instrument, measurement, tags, state) =>
        {
            var dict = new Dictionary<string, object?>();
            foreach (var tag in tags)
            {
                dict[tag.Key] = tag.Value;
            }
            captured.Add(new CapturedMeasurement<long>
            {
                InstrumentName = instrument.Name,
                Value = measurement,
                Tags = dict
            });
        });
        meterListener.Start();

        // Act
        ResilienceMeter.RecordCircuitStateChange("cb-policy", state, tenantId: tenantId);

        // Assert
        meterListener.RecordObservableInstruments();
        var item = captured.FirstOrDefault(c => c.InstrumentName == "resilience.circuit_breaker.state_changes" && Equals(c.Tags.GetValueOrDefault("resilience.policy"), "cb-policy"));
        item.Should().NotBeNull();
        item!.Value.Should().Be(1);
        item.Tags["resilience.policy"].Should().Be("cb-policy");
        item.Tags["resilience.circuit.state"].Should().Be(state.ToString());

        if (hasTenantTag)
        {
            item.Tags["resilience.tenant_id"].Should().Be(tenantId);
        }
        else
        {
            item.Tags.ContainsKey("resilience.tenant_id").Should().BeFalse();
        }
    }

    [Theory]
    [InlineData("tenant-T", true)]
    [InlineData(null, false)]
    [InlineData("", false)]
    public void RecordTimeout_WhenInvoked_RecordsCounterMeasurementAndTags(string? tenantId, bool hasTenantTag)
    {
        // Arrange
        var captured = new List<CapturedMeasurement<long>>();
        using var meterListener = new MeterListener();
        meterListener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == ResilienceMeter.MeterName)
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        meterListener.SetMeasurementEventCallback<long>((instrument, measurement, tags, state) =>
        {
            var dict = new Dictionary<string, object?>();
            foreach (var tag in tags)
            {
                dict[tag.Key] = tag.Value;
            }
            captured.Add(new CapturedMeasurement<long>
            {
                InstrumentName = instrument.Name,
                Value = measurement,
                Tags = dict
            });
        });
        meterListener.Start();

        // Act
        ResilienceMeter.RecordTimeout("timeout-policy", "FetchRemote", tenantId: tenantId);

        // Assert
        meterListener.RecordObservableInstruments();
        var item = captured.FirstOrDefault(c => c.InstrumentName == "resilience.timeout.rejections" && Equals(c.Tags.GetValueOrDefault("resilience.policy"), "timeout-policy"));
        item.Should().NotBeNull();
        item!.Value.Should().Be(1);
        item.Tags["resilience.policy"].Should().Be("timeout-policy");
        item.Tags["resilience.operation"].Should().Be("FetchRemote");

        if (hasTenantTag)
        {
            item.Tags["resilience.tenant_id"].Should().Be(tenantId);
        }
        else
        {
            item.Tags.ContainsKey("resilience.tenant_id").Should().BeFalse();
        }
    }

    [Theory]
    [InlineData("tenant-RL", true)]
    [InlineData(null, false)]
    [InlineData("", false)]
    public void RecordRateLimitRejection_WhenInvoked_RecordsCounterMeasurementAndTags(string? tenantId, bool hasTenantTag)
    {
        // Arrange
        var captured = new List<CapturedMeasurement<long>>();
        using var meterListener = new MeterListener();
        meterListener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == ResilienceMeter.MeterName)
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        meterListener.SetMeasurementEventCallback<long>((instrument, measurement, tags, state) =>
        {
            var dict = new Dictionary<string, object?>();
            foreach (var tag in tags)
            {
                dict[tag.Key] = tag.Value;
            }
            captured.Add(new CapturedMeasurement<long>
            {
                InstrumentName = instrument.Name,
                Value = measurement,
                Tags = dict
            });
        });
        meterListener.Start();

        // Act
        ResilienceMeter.RecordRateLimitRejection("rl-policy", "CallApi", tenantId: tenantId);

        // Assert
        meterListener.RecordObservableInstruments();
        var item = captured.FirstOrDefault(c => c.InstrumentName == "resilience.rate_limiter.rejections" && Equals(c.Tags.GetValueOrDefault("resilience.policy"), "rl-policy"));
        item.Should().NotBeNull();
        item!.Value.Should().Be(1);
        item.Tags["resilience.policy"].Should().Be("rl-policy");
        item.Tags["resilience.operation"].Should().Be("CallApi");

        if (hasTenantTag)
        {
            item.Tags["resilience.tenant_id"].Should().Be(tenantId);
        }
        else
        {
            item.Tags.ContainsKey("resilience.tenant_id").Should().BeFalse();
        }
    }

    [Fact]
    public void RecordExecution_WhenIncludeTenantIdTagIsFalse_OmitsTenantTag()
    {
        ResilienceMeter.IncludeTenantIdTag = false;
        try
        {
            var captured = new List<CapturedMeasurement<double>>();
            using var meterListener = new MeterListener();
            meterListener.InstrumentPublished = (instrument, listener) =>
            {
                if (instrument.Meter.Name == ResilienceMeter.MeterName)
                {
                    listener.EnableMeasurementEvents(instrument);
                }
            };
            meterListener.SetMeasurementEventCallback<double>((instrument, measurement, tags, state) =>
            {
                var dict = new Dictionary<string, object?>();
                foreach (var tag in tags)
                {
                    dict[tag.Key] = tag.Value;
                }
                captured.Add(new CapturedMeasurement<double>
                {
                    InstrumentName = instrument.Name,
                    Value = measurement,
                    Tags = dict
                });
            });
            meterListener.Start();

            ResilienceMeter.RecordExecution("guarded-policy", "Execute", 10.0, isSuccess: true, tenantId: "tenant-cardinality-risk");

            meterListener.RecordObservableInstruments();
            var item = captured.FirstOrDefault(c => c.InstrumentName == "resilience.execution.duration");
            item.Should().NotBeNull();
            item!.Tags.ContainsKey("resilience.tenant_id").Should().BeFalse();
        }
        finally
        {
            ResilienceMeter.IncludeTenantIdTag = true;
        }
    }

    [Theory]
    [InlineData("tenant-99", true)]
    [InlineData(null, false)]
    [InlineData("", false)]
    public void RecordCircuitBreakerRejection_WhenInvoked_RecordsCounterMeasurementAndTags(string? tenantId, bool hasTenantTag)
    {
        // Arrange
        var captured = new List<CapturedMeasurement<long>>();
        using var meterListener = new MeterListener();
        meterListener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == ResilienceMeter.MeterName)
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        meterListener.SetMeasurementEventCallback<long>((instrument, measurement, tags, state) =>
        {
            var dict = new Dictionary<string, object?>();
            foreach (var tag in tags)
            {
                dict[tag.Key] = tag.Value;
            }
            captured.Add(new CapturedMeasurement<long>
            {
                InstrumentName = instrument.Name,
                Value = measurement,
                Tags = dict
            });
        });
        meterListener.Start();

        // Act
        ResilienceMeter.RecordCircuitBreakerRejection("cb-policy", "QueryService", tenantId: tenantId);

        // Assert
        meterListener.RecordObservableInstruments();
        var item = captured.FirstOrDefault(c => c.InstrumentName == "resilience.circuit_breaker.rejections" && Equals(c.Tags.GetValueOrDefault("resilience.policy"), "cb-policy"));
        item.Should().NotBeNull();
        item!.Value.Should().Be(1);
        item.Tags["resilience.policy"].Should().Be("cb-policy");
        item.Tags["resilience.operation"].Should().Be("QueryService");

        if (hasTenantTag)
        {
            item.Tags["resilience.tenant_id"].Should().Be(tenantId);
        }
        else
        {
            item.Tags.ContainsKey("resilience.tenant_id").Should().BeFalse();
        }
    }

    [Fact]
    public void RecordCircuitBreakerRejection_WhenIncludeTenantIdTagIsFalse_OmitsTenantTag()
    {
        ResilienceMeter.IncludeTenantIdTag = false;
        try
        {
            var captured = new List<CapturedMeasurement<long>>();
            using var meterListener = new MeterListener();
            meterListener.InstrumentPublished = (instrument, listener) =>
            {
                if (instrument.Meter.Name == ResilienceMeter.MeterName)
                {
                    listener.EnableMeasurementEvents(instrument);
                }
            };
            meterListener.SetMeasurementEventCallback<long>((instrument, measurement, tags, state) =>
            {
                var dict = new Dictionary<string, object?>();
                foreach (var tag in tags)
                {
                    dict[tag.Key] = tag.Value;
                }
                captured.Add(new CapturedMeasurement<long>
                {
                    InstrumentName = instrument.Name,
                    Value = measurement,
                    Tags = dict
                });
            });
            meterListener.Start();

            ResilienceMeter.RecordCircuitBreakerRejection("cb-policy", "QueryService", tenantId: "tenant-cardinality-risk");

            meterListener.RecordObservableInstruments();
            var item = captured.FirstOrDefault(c => c.InstrumentName == "resilience.circuit_breaker.rejections");
            item.Should().NotBeNull();
            item!.Tags.ContainsKey("resilience.tenant_id").Should().BeFalse();
        }
        finally
        {
            ResilienceMeter.IncludeTenantIdTag = true;
        }
    }

    #region Metric Cardinality & Route Normalization Tests

    [Theory]
    [InlineData("GET /orders/d290f1ee-6c54-4b01-90e6-d701748f0851", "GET /orders/{guid}")]
    [InlineData("POST /api/v1/users/42/items/99", "POST /api/v1/users/{id}/items/{id}")]
    [InlineData("GET /search?q=test&limit=10", "GET /search")]
    [InlineData("GET /products/123?sort=asc", "GET /products/{id}")]
    public void NormalizeOperationName_WithDynamicSegments_NormalizesAndStripsQuery(string input, string expected)
    {
        var result = ResilienceMeter.NormalizeOperationName(input);
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void NormalizeOperationName_NullOrWhitespace_ReturnsUnspecified(string? input)
    {
        var result = ResilienceMeter.NormalizeOperationName(input);
        result.Should().Be("unspecified");
    }

    [Fact]
    public void NormalizeOperationName_LongString_TruncatesToMaxLength()
    {
        var longOp = new string('x', 100);
        var result = ResilienceMeter.NormalizeOperationName(longOp);
        result.Length.Should().Be(64);
    }

    [Fact]
    public void RecordExecution_WhenIncludeOperationNameTagIsFalse_OmitsOperationTag()
    {
        try
        {
            ResilienceMeter.IncludeOperationNameTag = false;
            var captured = new List<CapturedMeasurement<double>>();
            using var meterListener = new MeterListener();
            meterListener.InstrumentPublished = (instrument, listener) =>
            {
                if (instrument.Meter.Name == ResilienceMeter.MeterName && instrument.Name == "resilience.execution.duration")
                {
                    listener.EnableMeasurementEvents(instrument);
                }
            };
            meterListener.SetMeasurementEventCallback<double>((instrument, measurement, tags, state) =>
            {
                var dict = new Dictionary<string, object?>();
                foreach (var tag in tags)
                {
                    dict[tag.Key] = tag.Value;
                }
                captured.Add(new CapturedMeasurement<double>
                {
                    InstrumentName = instrument.Name,
                    Value = measurement,
                    Tags = dict
                });
            });
            meterListener.Start();

            ResilienceMeter.RecordExecution("test-policy", "GET /items/1", 10.0, true);

            var item = captured.Should().ContainSingle().Subject;
            item.Tags.ContainsKey("resilience.operation").Should().BeFalse();
        }
        finally
        {
            ResilienceMeter.IncludeOperationNameTag = true;
        }
    }

    [Fact]
    public void RecordExecution_MultipleDynamicGuids_EmitsSingleNormalizedOperationTag()
    {
        var captured = new List<CapturedMeasurement<double>>();
        using var meterListener = new MeterListener();
        meterListener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == ResilienceMeter.MeterName && instrument.Name == "resilience.execution.duration")
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        meterListener.SetMeasurementEventCallback<double>((instrument, measurement, tags, state) =>
        {
            var dict = new Dictionary<string, object?>();
            foreach (var tag in tags)
            {
                dict[tag.Key] = tag.Value;
            }
            captured.Add(new CapturedMeasurement<double>
            {
                InstrumentName = instrument.Name,
                Value = measurement,
                Tags = dict
            });
        });
        meterListener.Start();

        for (int i = 0; i < 20; i++)
        {
            ResilienceMeter.RecordExecution("bounded-policy", $"GET /orders/{Guid.NewGuid()}", 5.0, true);
        }

        captured.Should().HaveCount(20);
        var distinctOperations = new HashSet<string>(captured.Select(c => (string)c.Tags["resilience.operation"]!));
        distinctOperations.Should().ContainSingle().Which.Should().Be("GET /orders/{guid}");
    }

    #endregion
}
