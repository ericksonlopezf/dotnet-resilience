// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;

namespace EricksonLopez.Resilience;

/// <summary>
/// Represents the execution context for a resilient operation within the EricksonLopez ecosystem.
/// </summary>
/// <remarks>
/// Encapsulates execution metadata including policy identification, operation naming, correlation tracking,
/// tenant isolation, and attempt tracking without introducing static or mutable ambient state.
/// <para>
/// The identity properties <see cref="PolicyName"/>, <see cref="OperationName"/>, <see cref="CorrelationId"/>,
/// <see cref="TenantId"/>, and <see cref="CancellationToken"/> are set at construction and are immutable for the lifetime
/// of the context instance. <see cref="SetProperty"/> mutates the internal properties dictionary thread-safely in-place.
/// <see cref="AttemptNumber"/> is an immutable attempt index: it defaults to 1 and can be updated thread-safely
/// via <see cref="WithAttemptNumber(int)"/> to obtain an attempt-scoped copy-on-write snapshot.
/// </para>
/// </remarks>
public sealed class ResilienceContext
{
    private static readonly IReadOnlyDictionary<string, object?> _emptyProperties = new System.Collections.ObjectModel.ReadOnlyDictionary<string, object?>(new Dictionary<string, object?>());
    private ConcurrentDictionary<string, object?>? _properties;

    /// <summary>
    /// Initializes a new instance of the <see cref="ResilienceContext"/> class with default initial attempt index (1).
    /// </summary>
    /// <param name="policyName">The unique identifier of the resilience policy.</param>
    /// <param name="operationName">The optional human-readable name of the executing operation.</param>
    /// <param name="correlationId">The optional correlation identifier for distributed tracing.</param>
    /// <param name="tenantId">The optional tenant identifier for multi-tenant isolation.</param>
    /// <param name="cancellationToken">The cancellation token associated with the execution.</param>
    /// <exception cref="ArgumentException"><paramref name="policyName"/> is <see langword="null"/> or whitespace.</exception>
    public ResilienceContext(
        string policyName,
        string? operationName = null,
        string? correlationId = null,
        string? tenantId = null,
        CancellationToken cancellationToken = default)
        : this(policyName, operationName, correlationId, tenantId, 1, cancellationToken)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ResilienceContext"/> class with an explicit attempt index.
    /// </summary>
    /// <param name="policyName">The unique identifier of the resilience policy.</param>
    /// <param name="operationName">The optional human-readable name of the executing operation.</param>
    /// <param name="correlationId">The optional correlation identifier for distributed tracing.</param>
    /// <param name="tenantId">The optional tenant identifier for multi-tenant isolation.</param>
    /// <param name="attemptNumber">The 1-based attempt index for this execution context.</param>
    /// <param name="cancellationToken">The cancellation token associated with the execution.</param>
    /// <exception cref="ArgumentException"><paramref name="policyName"/> is <see langword="null"/> or whitespace.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="attemptNumber"/> is less than 0.</exception>
    public ResilienceContext(
        string policyName,
        string? operationName,
        string? correlationId,
        string? tenantId,
        int attemptNumber,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(policyName);
        ArgumentOutOfRangeException.ThrowIfLessThan(attemptNumber, 0);

        PolicyName = policyName;
        OperationName = operationName ?? policyName;
        CorrelationId = correlationId;
        TenantId = tenantId;
        AttemptNumber = attemptNumber;
        CancellationToken = cancellationToken;
    }

    /// <summary>
    /// Gets the unique name of the resilience policy.
    /// </summary>
    public string PolicyName { get; }

    /// <summary>
    /// Gets the human-readable name of the executing operation.
    /// </summary>
    public string OperationName { get; }

    /// <summary>
    /// Gets the correlation identifier for distributed tracing and logging.
    /// </summary>
    public string? CorrelationId { get; }

    /// <summary>
    /// Gets the tenant identifier for multi-tenant partition and isolation.
    /// </summary>
    public string? TenantId { get; }

    /// <summary>
    /// Gets the cancellation token governing this execution.
    /// </summary>
    public CancellationToken CancellationToken { get; }

    /// <summary>
    /// Gets the current execution attempt index (1-based).
    /// </summary>
    /// <remarks>
    /// <see cref="AttemptNumber"/> is immutable for the lifetime of this context instance, defaulting to <c>1</c>.
    /// To produce a context with an updated attempt index without mutating shared state or introducing data races
    /// across parallel speculative attempts (e.g. hedging), call <see cref="WithAttemptNumber(int)"/>.
    /// </remarks>
    public int AttemptNumber { get; init; } = 1;

    /// <summary>
    /// Gets a read-only view of custom context properties.
    /// </summary>
    public IReadOnlyDictionary<string, object?> Properties => _properties ?? _emptyProperties;

    /// <summary>
    /// Creates a new <see cref="ResilienceContext"/> instance with the specified operation name.
    /// </summary>
    /// <param name="operationName">The operation name.</param>
    /// <returns>A new context instance with the updated operation name.</returns>
    public ResilienceContext WithOperationName(string operationName)
    {
        if (string.Equals(operationName, OperationName, StringComparison.Ordinal))
        {
            return this;
        }

        var next = new ResilienceContext(PolicyName, operationName, CorrelationId, TenantId, AttemptNumber, CancellationToken);
        CopyPropertiesTo(next);
        return next;
    }

    /// <summary>
    /// Creates a new <see cref="ResilienceContext"/> instance with the specified correlation identifier.
    /// </summary>
    /// <param name="correlationId">The correlation identifier.</param>
    /// <returns>A new context instance with the updated correlation identifier.</returns>
    public ResilienceContext WithCorrelationId(string correlationId)
    {
        if (string.Equals(correlationId, CorrelationId, StringComparison.Ordinal))
        {
            return this;
        }

        var next = new ResilienceContext(PolicyName, OperationName, correlationId, TenantId, AttemptNumber, CancellationToken);
        CopyPropertiesTo(next);
        return next;
    }

    /// <summary>
    /// Returns a cloned context carrying <paramref name="tenantId"/>, or the current instance when equal by ordinal comparison.
    /// </summary>
    /// <param name="tenantId">Tenant partition identifier propagated across pipeline stages and telemetry.</param>
    /// <returns>A context carrying <paramref name="tenantId"/> and shallow-copied property entries.</returns>
    public ResilienceContext WithTenantId(string tenantId)
    {
        if (string.Equals(tenantId, TenantId, StringComparison.Ordinal))
        {
            return this;
        }

        var next = new ResilienceContext(PolicyName, OperationName, CorrelationId, tenantId, AttemptNumber, CancellationToken);
        CopyPropertiesTo(next);
        return next;
    }

    /// <summary>
    /// Creates a new <see cref="ResilienceContext"/> instance with the specified attempt number.
    /// </summary>
    /// <param name="attemptNumber">The attempt number.</param>
    /// <returns>A new context instance with the updated attempt number.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="attemptNumber"/> is less than 0.</exception>
    public ResilienceContext WithAttemptNumber(int attemptNumber)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(attemptNumber, 0);

        if (attemptNumber == AttemptNumber)
        {
            return this;
        }

        var next = new ResilienceContext(PolicyName, OperationName, CorrelationId, TenantId, attemptNumber, CancellationToken);
        CopyPropertiesTo(next);
        return next;
    }

    /// <summary>
    /// Sets a custom property value in the execution context.
    /// </summary>
    /// <param name="key">The property key.</param>
    /// <param name="value">The property value.</param>
    /// <returns>The current context instance for method chaining.</returns>
    /// <exception cref="ArgumentException"><paramref name="key"/> is <see langword="null"/> or whitespace.</exception>
    public ResilienceContext SetProperty(string key, object? value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        var props = LazyInitializer.EnsureInitialized(ref _properties, static () => new ConcurrentDictionary<string, object?>(StringComparer.OrdinalIgnoreCase));
        props[key] = value;
        return this;
    }

    /// <summary>
    /// Attempts to retrieve a strongly-typed property value from the execution context.
    /// </summary>
    /// <typeparam name="T">The expected type of the property value.</typeparam>
    /// <param name="key">The property key.</param>
    /// <param name="value">When this method returns, contains the property value if found and of type <typeparamref name="T"/>; otherwise, the default value.</param>
    /// <returns><see langword="true"/> if the property exists and matches the specified type; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="key"/> is <see langword="null"/> or whitespace.</exception>
    public bool TryGetProperty<T>(string key, out T? value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        if (_properties != null && _properties.TryGetValue(key, out var raw) && raw is T typedValue)
        {
            value = typedValue;
            return true;
        }

        value = default;
        return false;
    }

    /// <summary>
    /// Creates a default empty context for a given policy name and cancellation token.
    /// </summary>
    /// <param name="policyName">The name of the resilience policy.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A new <see cref="ResilienceContext"/> instance.</returns>
    /// <exception cref="ArgumentException"><paramref name="policyName"/> is <see langword="null"/> or whitespace.</exception>
    public static ResilienceContext Create(string policyName, CancellationToken cancellationToken = default)
    {
        return new ResilienceContext(policyName, cancellationToken: cancellationToken);
    }

    /// <summary>
    /// Creates a default empty context for a given policy name, initial attempt number, and optional cancellation token.
    /// </summary>
    /// <param name="policyName">The name of the resilience policy.</param>
    /// <param name="attemptNumber">The initial attempt index.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A new <see cref="ResilienceContext"/> instance.</returns>
    /// <exception cref="ArgumentException"><paramref name="policyName"/> is <see langword="null"/> or whitespace.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="attemptNumber"/> is less than 0.</exception>
    public static ResilienceContext Create(string policyName, int attemptNumber, CancellationToken cancellationToken = default)
    {
        return new ResilienceContext(policyName, operationName: null, correlationId: null, tenantId: null, attemptNumber, cancellationToken);
    }

    /// <summary>
    /// Creates a new <see cref="ResilienceContext"/> instance with the specified cancellation token while preserving all metadata and properties.
    /// </summary>
    /// <param name="cancellationToken">The new cancellation token.</param>
    /// <returns>A new context instance with the updated cancellation token.</returns>
    public ResilienceContext WithCancellationToken(CancellationToken cancellationToken)
    {
        if (cancellationToken == CancellationToken)
        {
            return this;
        }

        var next = new ResilienceContext(PolicyName, OperationName, CorrelationId, TenantId, AttemptNumber, cancellationToken);
        CopyPropertiesTo(next);
        return next;
    }

    /// <summary>
    /// Copies all custom properties from this context to the specified destination context.
    /// </summary>
    /// <param name="destination">The destination context.</param>
    /// <exception cref="ArgumentNullException"><paramref name="destination"/> is <see langword="null"/>.</exception>
    public void CopyPropertiesTo(ResilienceContext destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        if (_properties != null && !_properties.IsEmpty)
        {
            foreach (var (k, v) in _properties)
            {
                destination.SetProperty(k, v);
            }
        }
    }
}
