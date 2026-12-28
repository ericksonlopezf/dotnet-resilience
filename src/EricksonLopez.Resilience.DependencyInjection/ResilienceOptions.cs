// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using EricksonLopez.Resilience.Builder;

namespace EricksonLopez.Resilience.DependencyInjection;

/// <summary>
/// Represents options for configuring the EricksonLopez resilience system during dependency injection setup.
/// </summary>
public sealed class ResilienceOptions
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ResilienceOptions"/> class.
    /// </summary>
    public ResilienceOptions()
    {
    }

    internal List<NamedPolicyRegistration> NamedRegistrations { get; } = new();
    internal List<ITypedPolicyRegistration> TypedRegistrations { get; } = new();

    /// <summary>
    /// Registers a named resilience policy configured via a builder delegate.
    /// </summary>
    /// <param name="policyName">The unique policy name.</param>
    /// <param name="configure">The builder configuration action.</param>
    /// <returns>The options instance for method chaining.</returns>
    /// <exception cref="ArgumentException"><paramref name="policyName"/> is <see langword="null"/> or whitespace.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is <see langword="null"/>.</exception>
    public ResilienceOptions AddPolicy(string policyName, Action<IResiliencePipelineBuilder> configure)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(policyName);
        ArgumentNullException.ThrowIfNull(configure);

        NamedRegistrations.Add(new NamedPolicyRegistration(policyName, configure));

        return this;
    }

    /// <summary>
    /// Registers a named strongly-typed resilience pipeline configured via a builder delegate.
    /// </summary>
    /// <typeparam name="TResult">The result type of the resilience pipeline.</typeparam>
    /// <param name="policyName">The unique policy name.</param>
    /// <param name="configure">The builder configuration action.</param>
    /// <returns>The options instance for method chaining.</returns>
    /// <exception cref="ArgumentException"><paramref name="policyName"/> is <see langword="null"/> or whitespace.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is <see langword="null"/>.</exception>
    public ResilienceOptions AddPipeline<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] TResult>(
        string policyName,
        Action<ResiliencePipelineBuilder<TResult>> configure)
    {
        TypedRegistrations.Add(new NamedTypedPolicyRegistration<TResult>(policyName, configure));

        return this;
    }
}
