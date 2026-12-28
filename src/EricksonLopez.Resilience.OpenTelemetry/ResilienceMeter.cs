// Copyright © Erickson Lopez. MIT License.
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Text.RegularExpressions;
using EricksonLopez.Resilience.Options;

namespace EricksonLopez.Resilience.OpenTelemetry;

/// <summary>
/// Provides OpenTelemetry metrics instrumentation for the EricksonLopez resilience ecosystem.
/// </summary>
public static partial class ResilienceMeter
{
    /// <summary>
    /// Gets the name of the OpenTelemetry meter.
    /// </summary>
    public const string MeterName = "EricksonLopez.Resilience";

    /// <summary>
    /// Gets the version of the OpenTelemetry meter.
    /// </summary>
    public const string MeterVersion = "3.0.0";

    private static readonly Meter _meter = new(MeterName, MeterVersion);

    private static readonly Histogram<double> _executionDuration = _meter.CreateHistogram<double>(
        "resilience.execution.duration",
        "ms",
        "Execution duration of resilient operations in milliseconds.");

    private static readonly Counter<long> _retryAttempts = _meter.CreateCounter<long>(
        "resilience.retry.attempts",
        "{attempt}",
        "Number of retry attempts executed.");

    private static readonly Counter<long> _circuitBreakerStateChanges = _meter.CreateCounter<long>(
        "resilience.circuit_breaker.state_changes",
        "{transition}",
        "Number of circuit breaker state transitions.");

    private static readonly Counter<long> _timeoutRejections = _meter.CreateCounter<long>(
        "resilience.timeout.rejections",
        "{rejection}",
        "Number of operations terminated due to timeout.");

    private static readonly Counter<long> _rateLimiterRejections = _meter.CreateCounter<long>(
        "resilience.rate_limiter.rejections",
        "{rejection}",
        "Number of operations rejected due to rate limiting.");

    private static readonly Counter<long> _circuitBreakerRejections = _meter.CreateCounter<long>(
        "resilience.circuit_breaker.rejections",
        "{rejection}",
        "Number of operations rejected due to open circuit breaker.");

    private const string _policyTagName = "resilience.policy";
    private const string _operationTagName = "resilience.operation";
    private const string _tenantIdTagName = "resilience.tenant_id";

    private static volatile bool _includeTenantIdTag;
    private static volatile bool _includeOperationNameTag = true;
    private static volatile int _maxOperationNameLength = 64;

    [GeneratedRegex(@"\b[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\b", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex GuidPattern();

    [GeneratedRegex(@"(?<=[/=])\d+(?=[/?&#]|$)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex NumericIdPattern();

    /// <summary>
    /// Gets or sets a value indicating whether tenant identifiers should be included in metric tags.
    /// Defaults to <see langword="false"/> to prevent metric cardinality explosion in multi-tenant environments.
    /// </summary>
    public static bool IncludeTenantIdTag
    {
        get => _includeTenantIdTag;
        set => _includeTenantIdTag = value;
    }

    /// <summary>
    /// Gets or sets a value indicating whether operation names should be included in metric tags.
    /// Defaults to <see langword="true"/>.
    /// </summary>
    public static bool IncludeOperationNameTag
    {
        get => _includeOperationNameTag;
        set => _includeOperationNameTag = value;
    }

    /// <summary>
    /// Gets or sets the maximum length for operation name tags. Longer strings are truncated to prevent unbounded cardinality.
    /// Defaults to 64 characters.
    /// </summary>
    public static int MaxOperationNameLength
    {
        get => _maxOperationNameLength;
        set => _maxOperationNameLength = value > 0 ? value : 64;
    }

    /// <summary>
    /// Normalizes an operation name or route template to bound cardinality by replacing GUIDs with {guid}, numeric IDs with {id},
    /// stripping query strings, and truncating to <see cref="MaxOperationNameLength"/>.
    /// </summary>
    /// <param name="operationName">The operation name to normalize.</param>
    /// <returns>The normalized, bounded operation name.</returns>
    public static string NormalizeOperationName(string? operationName)
    {
        if (string.IsNullOrWhiteSpace(operationName))
        {
            return "unspecified";
        }

        var normalized = operationName.Trim();

        var queryIndex = normalized.IndexOf('?');
        if (queryIndex >= 0)
        {
            normalized = normalized.Substring(0, queryIndex);
        }

        normalized = GuidPattern().Replace(normalized, "{guid}");
        normalized = NumericIdPattern().Replace(normalized, "{id}");

        var maxLength = _maxOperationNameLength;
        if (normalized.Length > maxLength)
        {
            normalized = normalized.Substring(0, maxLength);
        }

        return normalized;
    }

    /// <summary>
    /// Records the execution duration and outcome of a resilient operation.
    /// </summary>
    /// <param name="policyName">The policy name.</param>
    /// <param name="operationName">The operation name.</param>
    /// <param name="durationMs">The execution duration in milliseconds.</param>
    /// <param name="isSuccess">A value indicating whether the execution succeeded.</param>
    /// <param name="tenantId">The optional tenant identifier.</param>
    public static void RecordExecution(
        string policyName,
        string operationName,
        double durationMs,
        bool isSuccess,
        string? tenantId = null)
    {
        if (!_executionDuration.Enabled)
        {
            return;
        }

        var safePolicy = string.IsNullOrWhiteSpace(policyName) ? "unspecified" : policyName;
        var tags = new TagList
        {
            { _policyTagName, safePolicy }
        };

        if (IncludeOperationNameTag)
        {
            tags.Add(_operationTagName, NormalizeOperationName(operationName));
        }

        tags.Add("resilience.status", isSuccess ? "success" : "failure");

        if (IncludeTenantIdTag && !string.IsNullOrEmpty(tenantId))
        {
            tags.Add(_tenantIdTagName, tenantId);
        }

        _executionDuration.Record(durationMs, tags);
    }

    /// <summary>
    /// Records a retry attempt for a given policy and operation.
    /// </summary>
    /// <param name="policyName">The policy name.</param>
    /// <param name="operationName">The operation name.</param>
    /// <param name="attemptNumber">The attempt number.</param>
    /// <param name="tenantId">The optional tenant identifier.</param>
    public static void RecordRetry(
        string policyName,
        string operationName,
        int attemptNumber,
        string? tenantId = null)
    {
        if (!_retryAttempts.Enabled)
        {
            return;
        }

        var safePolicy = string.IsNullOrWhiteSpace(policyName) ? "unspecified" : policyName;
        var tags = new TagList
        {
            { _policyTagName, safePolicy }
        };

        if (IncludeOperationNameTag)
        {
            tags.Add(_operationTagName, NormalizeOperationName(operationName));
        }

        tags.Add("resilience.attempt", attemptNumber);

        if (IncludeTenantIdTag && !string.IsNullOrEmpty(tenantId))
        {
            tags.Add(_tenantIdTagName, tenantId);
        }

        _retryAttempts.Add(1, tags);
    }

    /// <summary>
    /// Records a circuit breaker state transition.
    /// </summary>
    /// <param name="policyName">The policy name.</param>
    /// <param name="state">The new circuit breaker state.</param>
    /// <param name="tenantId">The optional tenant identifier.</param>
    public static void RecordCircuitStateChange(
        string policyName,
        CircuitBreakerState state,
        string? tenantId = null)
    {
        if (!_circuitBreakerStateChanges.Enabled)
        {
            return;
        }

        var safePolicy = string.IsNullOrWhiteSpace(policyName) ? "unspecified" : policyName;
        var tags = new TagList
        {
            { _policyTagName, safePolicy },
            { "resilience.circuit.state", state.ToString() }
        };

        if (IncludeTenantIdTag && !string.IsNullOrEmpty(tenantId))
        {
            tags.Add(_tenantIdTagName, tenantId);
        }

        _circuitBreakerStateChanges.Add(1, tags);
    }

    /// <summary>
    /// Records a timeout rejection.
    /// </summary>
    /// <param name="policyName">The policy name.</param>
    /// <param name="operationName">The operation name.</param>
    /// <param name="tenantId">The optional tenant identifier.</param>
    public static void RecordTimeout(
        string policyName,
        string operationName,
        string? tenantId = null)
    {
        if (!_timeoutRejections.Enabled)
        {
            return;
        }

        var safePolicy = string.IsNullOrWhiteSpace(policyName) ? "unspecified" : policyName;
        var tags = new TagList
        {
            { _policyTagName, safePolicy }
        };

        if (IncludeOperationNameTag)
        {
            tags.Add(_operationTagName, NormalizeOperationName(operationName));
        }

        if (IncludeTenantIdTag && !string.IsNullOrEmpty(tenantId))
        {
            tags.Add(_tenantIdTagName, tenantId);
        }

        _timeoutRejections.Add(1, tags);
    }

    /// <summary>
    /// Records a rate limiter rejection.
    /// </summary>
    /// <param name="policyName">The policy name.</param>
    /// <param name="operationName">The operation name.</param>
    /// <param name="tenantId">The optional tenant identifier.</param>
    public static void RecordRateLimitRejection(
        string policyName,
        string operationName,
        string? tenantId = null)
    {
        if (!_rateLimiterRejections.Enabled)
        {
            return;
        }

        var safePolicy = string.IsNullOrWhiteSpace(policyName) ? "unspecified" : policyName;
        var tags = new TagList
        {
            { _policyTagName, safePolicy }
        };

        if (IncludeOperationNameTag)
        {
            tags.Add(_operationTagName, NormalizeOperationName(operationName));
        }

        if (IncludeTenantIdTag && !string.IsNullOrEmpty(tenantId))
        {
            tags.Add(_tenantIdTagName, tenantId);
        }

        _rateLimiterRejections.Add(1, tags);
    }

    /// <summary>
    /// Records a circuit breaker rejection due to open circuit state.
    /// </summary>
    /// <param name="policyName">The policy name.</param>
    /// <param name="operationName">The operation name.</param>
    /// <param name="tenantId">The optional tenant identifier.</param>
    public static void RecordCircuitBreakerRejection(
        string policyName,
        string operationName,
        string? tenantId = null)
    {
        if (!_circuitBreakerRejections.Enabled)
        {
            return;
        }

        var safePolicy = string.IsNullOrWhiteSpace(policyName) ? "unspecified" : policyName;
        var tags = new TagList
        {
            { _policyTagName, safePolicy }
        };

        if (IncludeOperationNameTag)
        {
            tags.Add(_operationTagName, NormalizeOperationName(operationName));
        }

        if (IncludeTenantIdTag && !string.IsNullOrEmpty(tenantId))
        {
            tags.Add(_tenantIdTagName, tenantId);
        }

        _circuitBreakerRejections.Add(1, tags);
    }
}
