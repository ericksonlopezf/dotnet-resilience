// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Resilience.Options;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace EricksonLopez.Resilience.AspNetCore.HealthChecks;

/// <summary>
/// Provides an ASP.NET Core <see cref="IHealthCheck"/> implementation that monitors resilience circuit breaker states.
/// </summary>
public sealed class ResilienceCircuitBreakerHealthCheck : IHealthCheck
{
    private readonly Func<CircuitBreakerState> _stateAccessor;
    private readonly string _policyName;

    /// <summary>
    /// Initializes a new instance of the <see cref="ResilienceCircuitBreakerHealthCheck"/> class.
    /// </summary>
    /// <param name="policyName">The logical policy name.</param>
    /// <param name="stateAccessor">The delegate returning the current circuit breaker state.</param>
    /// <exception cref="ArgumentException"><paramref name="policyName"/> is <see langword="null"/> or whitespace.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="stateAccessor"/> is <see langword="null"/>.</exception>
    public ResilienceCircuitBreakerHealthCheck(string policyName, Func<CircuitBreakerState> stateAccessor)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(policyName);
        _policyName = policyName;
        _stateAccessor = stateAccessor ?? throw new ArgumentNullException(nameof(stateAccessor));
    }

    /// <summary>
    /// Evaluates the current circuit breaker state for the configured resilience policy and returns the corresponding health check result.
    /// </summary>
    /// <param name="context">The health check context containing registration metadata.</param>
    /// <param name="cancellationToken">A cancellation token accepted to satisfy the <see cref="IHealthCheck"/> contract; not observed during synchronous state evaluation.</param>
    /// <returns>
    /// A completed <see cref="Task{TResult}"/> containing <see cref="HealthStatus.Healthy"/> when closed,
    /// <see cref="HealthStatus.Degraded"/> when half-open, or the configured failure status when open, isolated, or evaluation fails.
    /// </returns>
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var failureStatus = context?.Registration?.FailureStatus ?? HealthStatus.Unhealthy;
        CircuitBreakerState state;
        try
        {
            state = _stateAccessor();
        }
        catch (Exception ex)
        {
            var errorData = new Dictionary<string, object>
            {
                ["resilience.policy"] = _policyName
            };
            return Task.FromResult(new HealthCheckResult(
                failureStatus,
                $"Circuit breaker '{_policyName}' state evaluation failed.",
                ex,
                errorData));
        }

        var data = new Dictionary<string, object>
        {
            ["resilience.policy"] = _policyName,
            ["resilience.circuit.state"] = state.ToString()
        };

        return state switch
        {
            CircuitBreakerState.Closed => Task.FromResult(HealthCheckResult.Healthy($"Circuit breaker '{_policyName}' is Closed (operational).", data)),
            CircuitBreakerState.HalfOpen => Task.FromResult(HealthCheckResult.Degraded($"Circuit breaker '{_policyName}' is Half-Open (probing).", data: data)),
            CircuitBreakerState.Open => Task.FromResult(new HealthCheckResult(failureStatus, $"Circuit breaker '{_policyName}' is Open (fast-rejecting).", exception: null, data: data)),
            CircuitBreakerState.Isolated => Task.FromResult(new HealthCheckResult(failureStatus, $"Circuit breaker '{_policyName}' is Isolated (manually disabled).", exception: null, data: data)),
            _ => Task.FromResult(new HealthCheckResult(failureStatus, $"Circuit breaker '{_policyName}' is in an unknown state.", exception: null, data: data))
        };
    }
}
