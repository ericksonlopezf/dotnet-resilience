// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace EricksonLopez.Resilience.Showcase.Support;

public sealed record ShowcasePolicyConfigDto(
    string PolicyName,
    int TimeoutSeconds,
    int MaxRetryAttempts,
    int RetryDelayMilliseconds,
    string BackoffType,
    double FailureRatio,
    int MinimumThroughput,
    int SamplingDurationSeconds,
    int BreakDurationSeconds,
    int PermitLimit,
    int QueueLimit,
    int WindowSeconds,
    string LimiterType);

public sealed record ShowcaseCheckoutSnapshotDto(
    Guid OrderId,
    string PaymentRef,
    decimal AmountPaid,
    string TenantId,
    string CorrelationId,
    DateTime TimestampUtc);

public sealed record ShowcaseAuditSummaryDto(
    string PolicyName,
    IReadOnlyList<string> Strategies,
    string NormalizedOperation,
    bool SanitizationVerified);

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ShowcasePolicyConfigDto))]
[JsonSerializable(typeof(ShowcaseCheckoutSnapshotDto))]
[JsonSerializable(typeof(ShowcaseAuditSummaryDto))]
public partial class ShowcaseJsonContext : JsonSerializerContext
{
}
