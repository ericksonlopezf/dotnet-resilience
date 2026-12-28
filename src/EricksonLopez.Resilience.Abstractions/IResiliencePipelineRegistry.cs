// Copyright © Erickson Lopez. MIT License.
using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading.Tasks;

namespace EricksonLopez.Resilience;

/// <summary>
/// Defines a registry for storing and retrieving configured resilience pipelines by their unique names.
/// </summary>
public interface IResiliencePipelineRegistry : IDisposable, IAsyncDisposable
{
    /// <summary>
    /// Releases all managed and unmanaged resources held by this resilience pipeline registry and its stored pipelines.
    /// </summary>
    void IDisposable.Dispose()
    {
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Asynchronously releases all managed and unmanaged resources held by this resilience pipeline registry and its stored pipelines.
    /// </summary>
    /// <returns>A <see cref="ValueTask"/> representing the asynchronous (or synchronously completed) disposal operation.</returns>
    ValueTask IAsyncDisposable.DisposeAsync()
    {
        Dispose();
        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// Retrieves a compiled resilience pipeline associated with the specified policy name.
    /// </summary>
    /// <param name="policyName">The unique name of the policy.</param>
    /// <returns>The resolved <see cref="IResiliencePipeline"/> instance.</returns>
    /// <exception cref="Exceptions.ResiliencePolicyNotFoundException">No pipeline is registered under the specified <paramref name="policyName"/>.</exception>
    IResiliencePipeline GetPipeline(string policyName);

    /// <summary>
    /// Retrieves a typed resilience pipeline associated with the specified policy name.
    /// </summary>
    /// <typeparam name="TResult">The expected result type of the pipeline.</typeparam>
    /// <param name="policyName">The unique name of the policy.</param>
    /// <returns>The resolved <see cref="IResiliencePipeline{TResult}"/> instance.</returns>
    /// <exception cref="ArgumentException"><paramref name="policyName"/> is <see langword="null"/> or whitespace.</exception>
    /// <exception cref="Exceptions.ResiliencePolicyNotFoundException">No typed pipeline is registered under the specified <paramref name="policyName"/>.</exception>
    IResiliencePipeline<TResult> GetPipeline<TResult>(string policyName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(policyName);
        return TryGetPipeline<TResult>(policyName, out var pipeline)
            ? pipeline
            : throw new Exceptions.ResiliencePolicyNotFoundException(policyName);
    }

    /// <summary>
    /// Attempts to retrieve a compiled resilience pipeline associated with the specified policy name.
    /// </summary>
    /// <param name="policyName">The unique name of the policy.</param>
    /// <param name="pipeline">When this method returns, contains the pipeline if found; otherwise, <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if the pipeline exists; otherwise, <see langword="false"/>.</returns>
    bool TryGetPipeline(string policyName, [NotNullWhen(true)] out IResiliencePipeline? pipeline);

    /// <summary>
    /// Attempts to retrieve a typed resilience pipeline associated with the specified policy name.
    /// </summary>
    /// <typeparam name="TResult">The expected result type of the pipeline.</typeparam>
    /// <param name="policyName">The unique name of the policy.</param>
    /// <param name="pipeline">When this method returns, contains the typed pipeline if found; otherwise, <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if the typed pipeline exists; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="policyName"/> is <see langword="null"/> or whitespace.</exception>
    bool TryGetPipeline<TResult>(string policyName, [NotNullWhen(true)] out IResiliencePipeline<TResult>? pipeline)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(policyName);
        pipeline = null;
        return false;
    }
}
