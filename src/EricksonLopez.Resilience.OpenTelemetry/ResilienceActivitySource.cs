// Copyright © Erickson Lopez. MIT License.
using System;
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace EricksonLopez.Resilience.OpenTelemetry;

/// <summary>
/// Provides OpenTelemetry activity source tracing instrumentation for the EricksonLopez resilience ecosystem.
/// </summary>
public static partial class ResilienceActivitySource
{
    /// <summary>
    /// Gets the name of the OpenTelemetry activity source.
    /// </summary>
    public const string SourceName = "EricksonLopez.Resilience";

    /// <summary>
    /// Gets the version of the OpenTelemetry activity source.
    /// </summary>
    public const string SourceVersion = "3.0.0";

    private static readonly ActivitySource _source = new(SourceName, SourceVersion);

    [GeneratedRegex(@"(?i)([a-z][a-z0-9+\-.]*://[^/\s:@]+:)([^@\s/]+)(@)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex UriUserInfoPattern();

    [GeneratedRegex(@"(?i)\b(authorization\s*[:=]\s*)?(bearer|basic|digest|sharedkey)\s+([a-zA-Z0-9_\-\.\~+/=]+)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex AuthHeaderPattern();

    [GeneratedRegex(@"(?i)(""|\b)(password|pwd|client_secret|secret_key|secret|access_token|refresh_token|token|apikey|api_key|api-key|x-api-key|accountkey|sharedaccesskey|primarykey)(""|\b)\s*([:=]\s*)(?:""[^""]*""|'[^']*'|[^\s;,}&""']+)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex KeyValueCredentialPattern();

    [GeneratedRegex(@"(?i)([?&](?:password|pwd|client_secret|secret_key|secret|access_token|refresh_token|token|apikey|api_key|api-key|x-api-key|sig|signature)=)([^&\s""']+)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex QueryCredentialPattern();

    private static volatile bool _enrichWithPayload;
    private static readonly Func<Exception, (string Message, string? StackTrace)> _defaultSanitizerDelegate = DefaultSanitize;
    private static volatile Func<Exception, (string Message, string? StackTrace)> _exceptionSanitizer = _defaultSanitizerDelegate;

    /// <summary>
    /// Gets or sets a value indicating whether request and response payloads may be attached to trace activities.
    /// Defaults to <see langword="false"/> to prevent credential and PII leakage into distributed traces.
    /// </summary>
    public static bool EnrichWithPayload
    {
        get => _enrichWithPayload;
        set => _enrichWithPayload = value;
    }

    /// <summary>
    /// Starts an internal execution activity when an OpenTelemetry listener is active.
    /// </summary>
    /// <param name="policyName">The logical resilience policy name.</param>
    /// <param name="operationName">The logical operation name.</param>
    /// <param name="tenantId">The optional tenant identifier.</param>
    /// <param name="correlationId">The optional correlation identifier.</param>
    /// <returns>The started <see cref="Activity"/>, or <see langword="null"/> when no listener is registered.</returns>
    public static Activity? StartExecutionActivity(
        string policyName,
        string operationName,
        string? tenantId = null,
        string? correlationId = null)
    {
        if (!_source.HasListeners())
        {
            return null;
        }

        var activity = _source.StartActivity("Resilience.Execute", ActivityKind.Internal);
        if (activity == null)
        {
            return null;
        }

        activity.SetTag("resilience.policy", string.IsNullOrWhiteSpace(policyName) ? "unspecified" : policyName);
        activity.SetTag("resilience.operation", string.IsNullOrWhiteSpace(operationName) ? "unspecified" : operationName);

        if (!string.IsNullOrEmpty(tenantId))
        {
            activity.SetTag("resilience.tenant_id", tenantId);
        }

        if (!string.IsNullOrEmpty(correlationId))
        {
            activity.SetTag("resilience.correlation_id", correlationId);
        }

        return activity;
    }

    /// <summary>
    /// Gets or sets the exception sanitizer delegate applied before recording exception messages and stack traces on spans.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.AllowNull]
    public static Func<Exception, (string Message, string? StackTrace)> ExceptionSanitizer
    {
        get => _exceptionSanitizer;
        set => _exceptionSanitizer = value ?? _defaultSanitizerDelegate;
    }

    /// <summary>
    /// Applies the default credential and secret redaction rules to an exception's message and stack trace.
    /// </summary>
    /// <param name="ex">The exception to sanitize.</param>
    /// <returns>A tuple containing the sanitized message and stack trace.</returns>
    public static (string Message, string? StackTrace) DefaultSanitize(Exception ex)
    {
        if (ex == null)
        {
            return (string.Empty, null);
        }

        return (SanitizeString(ex.Message) ?? string.Empty, SanitizeString(ex.ToString()));
    }

    /// <summary>
    /// Redacts common bearer tokens, basic auth credentials, URL userinfo secrets, API keys, and passwords from a string.
    /// </summary>
    /// <param name="input">The raw input string.</param>
    /// <returns>The sanitized string with sensitive values replaced by <c>[REDACTED]</c>.</returns>
    public static string? SanitizeString(string? input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return input;
        }

        try
        {
            var sanitized = UriUserInfoPattern().Replace(input, "$1[REDACTED]$3");
            sanitized = AuthHeaderPattern().Replace(sanitized, "$1$2 [REDACTED]");
            sanitized = KeyValueCredentialPattern().Replace(sanitized, "$1$2$3$4[REDACTED]");
            sanitized = QueryCredentialPattern().Replace(sanitized, "$1[REDACTED]");
            return sanitized;
        }
        catch (RegexMatchTimeoutException)
        {
            return "[REDACTED_TIMEOUT]";
        }
    }

    /// <summary>
    /// Records an exception event on the provided activity after applying credential sanitization.
    /// </summary>
    /// <param name="activity">The target activity.</param>
    /// <param name="exception">The exception to record.</param>
    public static void RecordException(Activity? activity, Exception exception)
    {
        if (activity == null || exception == null)
        {
            return;
        }

        string message;
        string? stackTrace;
        var sanitizer = _exceptionSanitizer;

        try
        {
            (message, stackTrace) = sanitizer(exception);
            if (!ReferenceEquals(sanitizer, _defaultSanitizerDelegate))
            {
                message = SanitizeString(message) ?? string.Empty;
                stackTrace = SanitizeString(stackTrace);
            }
        }
        catch
        {
            message = SanitizeString(exception.Message) ?? exception.GetType().Name;
            stackTrace = null;
        }

        activity.SetStatus(ActivityStatusCode.Error, message);

        var tags = new ActivityTagsCollection
        {
            { "exception.type", exception.GetType().FullName ?? exception.GetType().Name },
            { "exception.message", message },
            { "exception.stacktrace", stackTrace }
        };

        activity.AddEvent(new ActivityEvent("exception", tags: tags));
    }

    /// <summary>
    /// Attaches the sanitized request payload to the activity if <see cref="EnrichWithPayload"/> is enabled.
    /// </summary>
    /// <param name="activity">The activity.</param>
    /// <param name="payload">The request payload string.</param>
    /// <param name="maxPayloadLength">The maximum length to attach before truncating.</param>
    public static void AttachRequestPayload(Activity? activity, string? payload, int maxPayloadLength = 1024)
    {
        if (activity == null || string.IsNullOrEmpty(payload) || !EnrichWithPayload || maxPayloadLength <= 0)
        {
            return;
        }

        var sanitized = SanitizeString(payload) ?? string.Empty;
        var truncated = sanitized.Length > maxPayloadLength ? sanitized.Substring(0, maxPayloadLength) : sanitized;
        activity.SetTag("resilience.payload.request", truncated);
    }

    /// <summary>
    /// Attaches the sanitized response payload to the activity if <see cref="EnrichWithPayload"/> is enabled.
    /// </summary>
    /// <param name="activity">The activity.</param>
    /// <param name="payload">The response payload string.</param>
    /// <param name="maxPayloadLength">The maximum length to attach before truncating.</param>
    public static void AttachResponsePayload(Activity? activity, string? payload, int maxPayloadLength = 1024)
    {
        if (activity == null || string.IsNullOrEmpty(payload) || !EnrichWithPayload || maxPayloadLength <= 0)
        {
            return;
        }

        var sanitized = SanitizeString(payload) ?? string.Empty;
        var truncated = sanitized.Length > maxPayloadLength ? sanitized.Substring(0, maxPayloadLength) : sanitized;
        activity.SetTag("resilience.payload.response", truncated);
    }
}
