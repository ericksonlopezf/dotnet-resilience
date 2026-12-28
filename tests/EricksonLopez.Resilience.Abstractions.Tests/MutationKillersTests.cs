// Copyright © Erickson Lopez. MIT License.
using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Resilience.Exceptions;
using Xunit;

namespace EricksonLopez.Resilience.Abstractions.Tests;

public sealed class MutationKillersTests
{
    [Fact]
    public void ResilienceContext_WithAttemptNumber_NegativeValue_ThrowsArgumentOutOfRangeException()
    {
        var ctx = ResilienceContext.Create("policy-a");
        ctx.WithAttemptNumber(0).AttemptNumber.Should().Be(0);

        Action negativeAct = () => ctx.WithAttemptNumber(-1);
        negativeAct.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task DefaultInterfaceMethods_OnRegistryAndPipelines_SuppressFinalizersAndValidatePolicyName()
    {
        IResiliencePipelineRegistry reg = new MinimalDimRegistry();

        Action nullGet = () => reg.GetPipeline<int>(null!);
        Action wsGet = () => reg.GetPipeline<int>("   ");
        Action nullTry = () => reg.TryGetPipeline<int>(null!, out _);
        Action wsTry = () => reg.TryGetPipeline<int>("", out _);

        nullGet.Should().Throw<ArgumentException>();
        wsGet.Should().Throw<ArgumentException>();
        nullTry.Should().Throw<ArgumentException>();
        wsTry.Should().Throw<ArgumentException>();

        FinalizerTracker.Reset();
        await AllocateAndDisposeDefaultsAsync();

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        FinalizerTracker.UntypedSyncFinalized.Should().Be(0);
        FinalizerTracker.UntypedAsyncFinalized.Should().Be(0);
        FinalizerTracker.TypedSyncFinalized.Should().Be(0);
        FinalizerTracker.TypedAsyncFinalized.Should().Be(0);
        FinalizerTracker.RegistrySyncFinalized.Should().Be(0);
        FinalizerTracker.RegistryAsyncFinalized.Should().Be(0);

        IResiliencePipelineRegistry trackingReg = new DisposeTrackingRegistry();
        await trackingReg.DisposeAsync();
        ((DisposeTrackingRegistry)trackingReg).SyncDisposeCalls.Should().Be(1);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task AllocateAndDisposeDefaultsAsync()
    {
        IResiliencePipeline pSync = new FinalizableUntypedPipeline(isAsyncTest: false);
        pSync.Dispose();

        IResiliencePipeline pAsync = new OverrideSyncOnlyUntypedPipeline();
        await pAsync.DisposeAsync();

        IResiliencePipeline<int> ptSync = new FinalizableTypedPipeline(isAsyncTest: false);
        ptSync.Dispose();

        IResiliencePipeline<int> ptAsync = new OverrideSyncOnlyTypedPipeline();
        await ptAsync.DisposeAsync();

        IResiliencePipelineRegistry rSync = new FinalizableRegistry(isAsyncTest: false);
        rSync.Dispose();

        IResiliencePipelineRegistry rAsync = new OverrideSyncOnlyRegistry();
        await rAsync.DisposeAsync();
    }

    private static class FinalizerTracker
    {
        public static int UntypedSyncFinalized;
        public static int UntypedAsyncFinalized;
        public static int TypedSyncFinalized;
        public static int TypedAsyncFinalized;
        public static int RegistrySyncFinalized;
        public static int RegistryAsyncFinalized;

        public static void Reset()
        {
            Volatile.Write(ref UntypedSyncFinalized, 0);
            Volatile.Write(ref UntypedAsyncFinalized, 0);
            Volatile.Write(ref TypedSyncFinalized, 0);
            Volatile.Write(ref TypedAsyncFinalized, 0);
            Volatile.Write(ref RegistrySyncFinalized, 0);
            Volatile.Write(ref RegistryAsyncFinalized, 0);
        }
    }

    private sealed class MinimalDimRegistry : IResiliencePipelineRegistry
    {
        public IResiliencePipeline GetPipeline(string policyName) => throw new ResiliencePolicyNotFoundException(policyName);
        public bool TryGetPipeline(string policyName, [NotNullWhen(true)] out IResiliencePipeline? pipeline)
        {
            pipeline = null;
            return false;
        }
    }

    private sealed class DisposeTrackingRegistry : IResiliencePipelineRegistry
    {
        public int SyncDisposeCalls { get; private set; }
        void IDisposable.Dispose() => SyncDisposeCalls++;
        public IResiliencePipeline GetPipeline(string policyName) => throw new ResiliencePolicyNotFoundException(policyName);
        public bool TryGetPipeline(string policyName, [NotNullWhen(true)] out IResiliencePipeline? pipeline)
        {
            pipeline = null;
            return false;
        }
    }

    private sealed class FinalizableUntypedPipeline : IResiliencePipeline
    {
        private readonly bool _isAsync;
        public FinalizableUntypedPipeline(bool isAsyncTest) => _isAsync = isAsyncTest;
        ~FinalizableUntypedPipeline()
        {
            if (_isAsync) Interlocked.Increment(ref FinalizerTracker.UntypedAsyncFinalized);
            else Interlocked.Increment(ref FinalizerTracker.UntypedSyncFinalized);
        }

        public ValueTask<TResult> ExecuteAsync<TResult>(Func<ResilienceContext, ValueTask<TResult>> operation, ResilienceContext context, CancellationToken cancellationToken = default) => operation(context);
        public ValueTask ExecuteAsync(Func<ResilienceContext, ValueTask> operation, ResilienceContext context, CancellationToken cancellationToken = default) => operation(context);
        public ValueTask<TResult> ExecuteAsync<TResult>(Func<CancellationToken, ValueTask<TResult>> operation, CancellationToken cancellationToken = default) => operation(cancellationToken);
        public ValueTask ExecuteAsync(Func<CancellationToken, ValueTask> operation, CancellationToken cancellationToken = default) => operation(cancellationToken);
    }

#pragma warning disable CA1816 // Intentional finalizer-suppression probe for IAsyncDisposable.DisposeAsync DIMs
    private sealed class OverrideSyncOnlyUntypedPipeline : IResiliencePipeline
    {
        // Overrides Dispose() WITHOUT calling GC.SuppressFinalize so ONLY IResiliencePipeline.DisposeAsync()'s own GC.SuppressFinalize suppresses the finalizer!
        void IDisposable.Dispose() { }
        ~OverrideSyncOnlyUntypedPipeline() => Interlocked.Increment(ref FinalizerTracker.UntypedAsyncFinalized);

        public ValueTask<TResult> ExecuteAsync<TResult>(Func<ResilienceContext, ValueTask<TResult>> operation, ResilienceContext context, CancellationToken cancellationToken = default) => operation(context);
        public ValueTask ExecuteAsync(Func<ResilienceContext, ValueTask> operation, ResilienceContext context, CancellationToken cancellationToken = default) => operation(context);
        public ValueTask<TResult> ExecuteAsync<TResult>(Func<CancellationToken, ValueTask<TResult>> operation, CancellationToken cancellationToken = default) => operation(cancellationToken);
        public ValueTask ExecuteAsync(Func<CancellationToken, ValueTask> operation, CancellationToken cancellationToken = default) => operation(cancellationToken);
    }

    private sealed class FinalizableTypedPipeline : IResiliencePipeline<int>
    {
        private readonly bool _isAsync;
        public FinalizableTypedPipeline(bool isAsyncTest) => _isAsync = isAsyncTest;
        ~FinalizableTypedPipeline()
        {
            if (_isAsync) Interlocked.Increment(ref FinalizerTracker.TypedAsyncFinalized);
            else Interlocked.Increment(ref FinalizerTracker.TypedSyncFinalized);
        }

        public ValueTask<int> ExecuteAsync(Func<ResilienceContext, ValueTask<int>> operation, ResilienceContext context, CancellationToken cancellationToken = default) => operation(context);
        public ValueTask<int> ExecuteAsync(Func<CancellationToken, ValueTask<int>> operation, CancellationToken cancellationToken = default) => operation(cancellationToken);
    }

    private sealed class OverrideSyncOnlyTypedPipeline : IResiliencePipeline<int>
    {
        void IDisposable.Dispose() { }
        ~OverrideSyncOnlyTypedPipeline() => Interlocked.Increment(ref FinalizerTracker.TypedAsyncFinalized);

        public ValueTask<int> ExecuteAsync(Func<ResilienceContext, ValueTask<int>> operation, ResilienceContext context, CancellationToken cancellationToken = default) => operation(context);
        public ValueTask<int> ExecuteAsync(Func<CancellationToken, ValueTask<int>> operation, CancellationToken cancellationToken = default) => operation(cancellationToken);
    }

    private sealed class FinalizableRegistry : IResiliencePipelineRegistry
    {
        private readonly bool _isAsync;
        public FinalizableRegistry(bool isAsyncTest) => _isAsync = isAsyncTest;
        ~FinalizableRegistry()
        {
            if (_isAsync) Interlocked.Increment(ref FinalizerTracker.RegistryAsyncFinalized);
            else Interlocked.Increment(ref FinalizerTracker.RegistrySyncFinalized);
        }

        public IResiliencePipeline GetPipeline(string policyName) => throw new ResiliencePolicyNotFoundException(policyName);
        public bool TryGetPipeline(string policyName, [NotNullWhen(true)] out IResiliencePipeline? pipeline)
        {
            pipeline = null;
            return false;
        }
    }

    private sealed class OverrideSyncOnlyRegistry : IResiliencePipelineRegistry
    {
        void IDisposable.Dispose() { }
        ~OverrideSyncOnlyRegistry() => Interlocked.Increment(ref FinalizerTracker.RegistryAsyncFinalized);

        public IResiliencePipeline GetPipeline(string policyName) => throw new ResiliencePolicyNotFoundException(policyName);
        public bool TryGetPipeline(string policyName, [NotNullWhen(true)] out IResiliencePipeline? pipeline)
        {
            pipeline = null;
            return false;
        }
    }
}
