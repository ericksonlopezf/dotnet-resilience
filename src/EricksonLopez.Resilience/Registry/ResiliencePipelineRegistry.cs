// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Resilience.Exceptions;

namespace EricksonLopez.Resilience.Registry;

/// <summary>
/// Represents a thread-safe in-memory registry holding compiled <see cref="IResiliencePipeline"/> instances indexed by policy name.
/// </summary>
public sealed class ResiliencePipelineRegistry : IResiliencePipelineRegistry, IDisposable, IAsyncDisposable
{
    private readonly ConcurrentDictionary<string, IResiliencePipeline> _pipelines = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<(string Name, Type ResultType), object> _typedPipelines = new(TypedPolicyKeyComparer.Instance);
    private readonly Lock _registrationLock = new();
    private int _disposed;

    internal sealed class TypedPolicyKeyComparer : IEqualityComparer<(string Name, Type ResultType)>
    {
        public static readonly TypedPolicyKeyComparer Instance = new();

        public bool Equals((string Name, Type ResultType) x, (string Name, Type ResultType) y) =>
            x.ResultType == y.ResultType && StringComparer.OrdinalIgnoreCase.Equals(x.Name, y.Name);

        public int GetHashCode((string Name, Type ResultType) obj) =>
            HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Name), obj.ResultType);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ResiliencePipelineRegistry"/> class.
    /// </summary>
    public ResiliencePipelineRegistry()
    {
    }

    /// <summary>
    /// Registers a compiled resilience pipeline under the specified policy name.
    /// </summary>
    /// <param name="policyName">The unique policy name.</param>
    /// <param name="pipeline">The compiled resilience pipeline instance.</param>
    /// <returns>The registry instance for chaining.</returns>
    /// <exception cref="ArgumentException"><paramref name="policyName"/> is <see langword="null"/> or whitespace.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="pipeline"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">The registry has already been disposed.</exception>
    public ResiliencePipelineRegistry Register(string policyName, IResiliencePipeline pipeline)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(policyName);
        ArgumentNullException.ThrowIfNull(pipeline);

        IResiliencePipeline? replaced = null;
        var disposedDuringRace = false;
        lock (_registrationLock)
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                disposedDuringRace = true;
            }
            else
            {
                if (_pipelines.TryGetValue(policyName, out var existing) && !ReferenceEquals(existing, pipeline))
                {
                    replaced = existing;
                }

                _pipelines[policyName] = pipeline;
            }
        }

        if (disposedDuringRace)
        {
            pipeline.Dispose();
            throw new ObjectDisposedException(nameof(ResiliencePipelineRegistry));
        }

        replaced?.Dispose();
        return this;
    }

    /// <summary>
    /// Registers a compiled typed resilience pipeline under the specified policy name.
    /// </summary>
    /// <typeparam name="TResult">The result type of the pipeline.</typeparam>
    /// <param name="policyName">The unique policy name.</param>
    /// <param name="pipeline">The compiled typed resilience pipeline instance.</param>
    /// <returns>The registry instance for chaining.</returns>
    /// <exception cref="ArgumentException"><paramref name="policyName"/> is <see langword="null"/> or whitespace.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="pipeline"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">The registry has already been disposed.</exception>
    public ResiliencePipelineRegistry Register<TResult>(string policyName, IResiliencePipeline<TResult> pipeline)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(policyName);
        ArgumentNullException.ThrowIfNull(pipeline);

        IDisposable? replaced = null;
        var disposedDuringRace = false;
        var key = (policyName, typeof(TResult));
        lock (_registrationLock)
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                disposedDuringRace = true;
            }
            else
            {
                if (_typedPipelines.TryGetValue(key, out var existingObj) &&
                    existingObj is IDisposable existing &&
                    !ReferenceEquals(existing, pipeline))
                {
                    replaced = existing;
                }

                _typedPipelines[key] = pipeline;
            }
        }

        if (disposedDuringRace)
        {
            (pipeline as IDisposable)?.Dispose();
            throw new ObjectDisposedException(nameof(ResiliencePipelineRegistry));
        }

        replaced?.Dispose();
        return this;
    }

    /// <inheritdoc/>
    public IResiliencePipeline GetPipeline(string policyName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(policyName);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

        if (_pipelines.TryGetValue(policyName, out var pipeline))
        {
            return pipeline;
        }

        throw new ResiliencePolicyNotFoundException(policyName);
    }

    /// <inheritdoc/>
    public IResiliencePipeline<TResult> GetPipeline<TResult>(string policyName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(policyName);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

        if (TryGetPipeline<TResult>(policyName, out var pipeline))
        {
            return pipeline;
        }

        throw new ResiliencePolicyNotFoundException(policyName);
    }

    /// <inheritdoc/>
    public bool TryGetPipeline(string policyName, [NotNullWhen(true)] out IResiliencePipeline? pipeline)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(policyName);
        if (Volatile.Read(ref _disposed) != 0)
        {
            pipeline = null;
            return false;
        }

        return _pipelines.TryGetValue(policyName, out pipeline);
    }

    /// <inheritdoc/>
    public bool TryGetPipeline<TResult>(string policyName, [NotNullWhen(true)] out IResiliencePipeline<TResult>? pipeline)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(policyName);
        if (Volatile.Read(ref _disposed) != 0)
        {
            pipeline = null;
            return false;
        }

        if (_typedPipelines.TryGetValue((policyName, typeof(TResult)), out var obj) && obj is IResiliencePipeline<TResult> typedPipeline)
        {
            pipeline = typedPipeline;
            return true;
        }

        pipeline = null;
        return false;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Calling this method multiple times is safe and idempotent. Any exceptions thrown while disposing
    /// individual pipelines are rethrown directly when single, or aggregated into an <see cref="AggregateException"/>.
    /// </remarks>
    public void Dispose()
    {
        IResiliencePipeline[] untypedSnapshot;
        object[] typedSnapshot;

        lock (_registrationLock)
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            untypedSnapshot = new IResiliencePipeline[_pipelines.Count];
            _pipelines.Values.CopyTo(untypedSnapshot, 0);
            _pipelines.Clear();

            typedSnapshot = new object[_typedPipelines.Count];
            _typedPipelines.Values.CopyTo(typedSnapshot, 0);
            _typedPipelines.Clear();
        }

        List<Exception>? exceptions = null;

        foreach (var pipeline in untypedSnapshot)
        {
            try
            {
                pipeline.Dispose();
            }
            catch (Exception ex)
            {
                (exceptions ??= new List<Exception>()).Add(ex);
            }
        }

        foreach (var obj in typedSnapshot)
        {
            if (obj is IDisposable disposable)
            {
                try
                {
                    disposable.Dispose();
                }
                catch (Exception ex)
                {
                    (exceptions ??= new List<Exception>()).Add(ex);
                }
            }
        }

        ThrowAggregatedIfNeeded(exceptions);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Calling this method multiple times is safe and idempotent. Any exceptions thrown while asynchronously
    /// disposing individual pipelines are rethrown directly when single, or aggregated into an <see cref="AggregateException"/>.
    /// </remarks>
    public async ValueTask DisposeAsync()
    {
        IResiliencePipeline[] untypedSnapshot;
        object[] typedSnapshot;

        lock (_registrationLock)
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            untypedSnapshot = new IResiliencePipeline[_pipelines.Count];
            _pipelines.Values.CopyTo(untypedSnapshot, 0);
            _pipelines.Clear();

            typedSnapshot = new object[_typedPipelines.Count];
            _typedPipelines.Values.CopyTo(typedSnapshot, 0);
            _typedPipelines.Clear();
        }

        List<Exception>? exceptions = null;

        foreach (var pipeline in untypedSnapshot)
        {
            try
            {
                await pipeline.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                (exceptions ??= new List<Exception>()).Add(ex);
            }
        }

        foreach (var obj in typedSnapshot)
        {
            try
            {
                if (obj is IAsyncDisposable asyncDisposable)
                {
                    await asyncDisposable.DisposeAsync().ConfigureAwait(false);
                }
                else if (obj is IDisposable disposable)
                {
                    disposable.Dispose();
                }
            }
            catch (Exception ex)
            {
                (exceptions ??= new List<Exception>()).Add(ex);
            }
        }

        ThrowAggregatedIfNeeded(exceptions);
    }

    private static void ThrowAggregatedIfNeeded(List<Exception>? exceptions)
    {
        if (exceptions is null || exceptions.Count == 0)
        {
            return;
        }

        if (exceptions.Count == 1)
        {
            ExceptionDispatchInfo.Capture(exceptions[0]).Throw();
        }

        throw new AggregateException(exceptions);
    }
}
