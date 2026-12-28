// Copyright © Erickson Lopez. MIT License.
using System;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Resilience;
using NSubstitute;
using Xunit;

namespace EricksonLopez.Resilience.Abstractions.Tests;

public sealed class ResiliencePipelineDisposalTests
{
    private sealed class MinimalDummyPipeline : IResiliencePipeline
    {
        public ValueTask<TResult> ExecuteAsync<TResult>(Func<ResilienceContext, ValueTask<TResult>> operation, ResilienceContext context, CancellationToken cancellationToken = default) => operation(context);
        public ValueTask<TResult> ExecuteAsync<TResult>(Func<CancellationToken, ValueTask<TResult>> operation, CancellationToken cancellationToken = default) => operation(cancellationToken);
        public ValueTask ExecuteAsync(Func<ResilienceContext, ValueTask> operation, ResilienceContext context, CancellationToken cancellationToken = default) => operation(context);
        public ValueTask ExecuteAsync(Func<CancellationToken, ValueTask> operation, CancellationToken cancellationToken = default) => operation(cancellationToken);
    }

    private sealed class MinimalDummyTypedPipeline<T> : IResiliencePipeline<T>
    {
        public ValueTask<T> ExecuteAsync(Func<ResilienceContext, ValueTask<T>> operation, ResilienceContext context, CancellationToken cancellationToken = default) => operation(context);
        public ValueTask<T> ExecuteAsync(Func<CancellationToken, ValueTask<T>> operation, CancellationToken cancellationToken = default) => operation(cancellationToken);
    }

    private sealed class CustomDisposablePipeline : IResiliencePipeline
    {
        public bool IsDisposed { get; private set; }
        public bool IsAsyncDisposed { get; private set; }

        public ValueTask<TResult> ExecuteAsync<TResult>(Func<ResilienceContext, ValueTask<TResult>> operation, ResilienceContext context, CancellationToken cancellationToken = default) => operation(context);
        public ValueTask<TResult> ExecuteAsync<TResult>(Func<CancellationToken, ValueTask<TResult>> operation, CancellationToken cancellationToken = default) => operation(cancellationToken);
        public ValueTask ExecuteAsync(Func<ResilienceContext, ValueTask> operation, ResilienceContext context, CancellationToken cancellationToken = default) => operation(context);
        public ValueTask ExecuteAsync(Func<CancellationToken, ValueTask> operation, CancellationToken cancellationToken = default) => operation(cancellationToken);

        public void Dispose()
        {
            IsDisposed = true;
            GC.SuppressFinalize(this);
        }

        public ValueTask DisposeAsync()
        {
            IsAsyncDisposed = true;
            Dispose();
            GC.SuppressFinalize(this);
            return ValueTask.CompletedTask;
        }
    }

    [Fact]
    public void IResiliencePipeline_Inherits_IDisposable_And_IAsyncDisposable()
    {
        typeof(IDisposable).IsAssignableFrom(typeof(IResiliencePipeline)).Should().BeTrue();
        typeof(IAsyncDisposable).IsAssignableFrom(typeof(IResiliencePipeline)).Should().BeTrue();

        typeof(IDisposable).IsAssignableFrom(typeof(IResiliencePipeline<string>)).Should().BeTrue();
        typeof(IAsyncDisposable).IsAssignableFrom(typeof(IResiliencePipeline<string>)).Should().BeTrue();
    }

    [Fact]
    public void DefaultInterface_Dispose_DoesNotThrow()
    {
        IResiliencePipeline pipeline = new MinimalDummyPipeline();
        var act = () => pipeline.Dispose();
        act.Should().NotThrow();

        IResiliencePipeline<string> typedPipeline = new MinimalDummyTypedPipeline<string>();
        var actTyped = () => typedPipeline.Dispose();
        actTyped.Should().NotThrow();
    }

    [Fact]
    public async Task DefaultInterface_DisposeAsync_DoesNotThrowAndCompletes()
    {
        IResiliencePipeline pipeline = new MinimalDummyPipeline();
        var vt = pipeline.DisposeAsync();
        vt.IsCompletedSuccessfully.Should().BeTrue();
        await vt;

        IResiliencePipeline<int> typedPipeline = new MinimalDummyTypedPipeline<int>();
        var vtTyped = typedPipeline.DisposeAsync();
        vtTyped.IsCompletedSuccessfully.Should().BeTrue();
        await vtTyped;
    }

    [Fact]
    public void CustomPipeline_ExplicitDispose_IsInvoked()
    {
        var pipeline = new CustomDisposablePipeline();
        IResiliencePipeline iface = pipeline;

        iface.Dispose();

        pipeline.IsDisposed.Should().BeTrue();
    }

    [Fact]
    public async Task CustomPipeline_ExplicitDisposeAsync_IsInvoked()
    {
        var pipeline = new CustomDisposablePipeline();
        IResiliencePipeline iface = pipeline;

        await iface.DisposeAsync();

        pipeline.IsAsyncDisposed.Should().BeTrue();
        pipeline.IsDisposed.Should().BeTrue();
    }
}
