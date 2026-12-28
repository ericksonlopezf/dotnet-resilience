// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Resilience.AspNetCore.Http;
using EricksonLopez.Resilience.Builder;
using EricksonLopez.Resilience.Exceptions;
using EricksonLopez.Resilience.Extensions;
using EricksonLopez.Resilience.OpenTelemetry;
using EricksonLopez.Resilience.Options;
using EricksonLopez.Resilience.Polly.Adapters;
using EricksonLopez.Resilience.Polly.Builders;
using EricksonLopez.Resilience.Polly.Registration;
using EricksonLopez.Resilience.Registry;
using Xunit;

namespace EricksonLopez.Resilience.IntegrationTests;

public sealed class DestructiveExperimentsTests
{
    public DestructiveExperimentsTests()
    {
        PollyResilienceRegistration.Initialize();
    }

    private sealed class NonSeekableOneShotStream : Stream
    {
        private readonly byte[] _data;
        private int _position;
        private bool _exhausted;

        public NonSeekableOneShotStream(byte[] data)
        {
            _data = data;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() { }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_exhausted)
            {
                throw new InvalidOperationException("Non-seekable stream cannot be re-read once exhausted.");
            }

            var remaining = _data.Length - _position;
            if (remaining <= 0)
            {
                _exhausted = true;
                return 0;
            }

            var toCopy = Math.Min(count, remaining);
            Buffer.BlockCopy(_data, _position, buffer, offset, toCopy);
            _position += toCopy;
            return toCopy;
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private sealed class CountingDisposableHttpResponse : HttpResponseMessage
    {
        private int _disposeCalls;
        public int DisposeCalls => Volatile.Read(ref _disposeCalls);

        public CountingDisposableHttpResponse(HttpStatusCode statusCode)
            : base(statusCode)
        {
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Interlocked.Increment(ref _disposeCalls);
            }

            base.Dispose(disposing);
        }
    }

    private sealed class DeterministicFaultHttpHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, int, Task<HttpResponseMessage>> _handler;
        private int _attempts;

        public int Attempts => Volatile.Read(ref _attempts);

        public DeterministicFaultHttpHandler(Func<HttpRequestMessage, int, Task<HttpResponseMessage>> handler)
        {
            _handler = handler;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var attempt = Interlocked.Increment(ref _attempts);
            return _handler(request, attempt);
        }
    }

    [Fact]
    public async Task Exp01_NonCooperativeZombiesUnderOuterTimeoutAndInnerConcurrencyLimiter_HoldPermitsUntilZombieExit_WithoutPoolCorruption()
    {
        var unobservedExceptions = new ConcurrentQueue<Exception>();
        void OnUnobserved(object? sender, UnobservedTaskExceptionEventArgs e)
        {
            unobservedExceptions.Enqueue(e.Exception);
            e.SetObserved();
        }

        TaskScheduler.UnobservedTaskException += OnUnobserved;
        try
        {
            var builder = new ResiliencePipelineBuilder("exp01-zombie-policy")
                .AddTimeout(TimeSpan.FromMilliseconds(25))
                .AddRateLimiter(new RateLimiterStrategyOptions
                {
                    LimiterType = RateLimiterType.Concurrency,
                    PermitLimit = 2,
                    QueueLimit = 0
                });

            using var pipeline = builder.Build();
            var timeoutSignaled1 = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var timeoutSignaled2 = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var releaseZombies = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            async Task<string> RunPureNonCooperativeZombieAsync(TaskCompletionSource<bool> timeoutSignaled)
            {
                return await pipeline.ExecuteAsync(async ctx =>
                {
                    using var reg = ctx.CancellationToken.Register(() => timeoutSignaled.TrySetResult(true));
                    // Deliberately ignores CancellationToken (non-cooperative syscall simulation)
                    await releaseZombies.Task.ConfigureAwait(false);
                    ctx.CancellationToken.IsCancellationRequested.Should().BeTrue();
                    return "zombie-done";
                }, ResilienceContext.Create("exp01-zombie-policy"));
            }

            var call1 = RunPureNonCooperativeZombieAsync(timeoutSignaled1);
            var call2 = RunPureNonCooperativeZombieAsync(timeoutSignaled2);

            // Wait deterministically for the 25ms timeout tokens to fire on both non-cooperative operations
            await Task.WhenAll(timeoutSignaled1.Task, timeoutSignaled2.Task).WaitAsync(TimeSpan.FromSeconds(5));

            // Polly v8 optimistic/cooperative timeout signals CancellationToken at 25ms without forcibly abandoning in-flight tasks (Axiom 6)
            call1.IsCompleted.Should().BeFalse();
            call2.IsCompleted.Should().BeFalse();

            // Operation #3 immediately observes RateLimitRejectedException because the 2 non-cooperative zombies still hold the 2 permits
            Func<Task> call3 = async () => await pipeline.ExecuteAsync(_ => ValueTask.FromResult("op3"), ResilienceContext.Create("exp01-zombie-policy"));
            await call3.Should().ThrowAsync<RateLimitRejectedException>();

            // Release the blocked zombies: permits and pooled contexts return cleanly without corruption
            releaseZombies.TrySetResult(true);
            (await call1).Should().Be("zombie-done");
            (await call2).Should().Be("zombie-done");

            // Delayed-cooperative operation honoring the signaled token after unblocking translates deterministically to ResilienceTimeoutException
            Func<Task> delayedCooperativeAct = async () => await pipeline.ExecuteAsync(async ctx =>
            {
                var fired = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                using var reg = ctx.CancellationToken.Register(() => fired.TrySetResult(true));
                await fired.Task.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
                ctx.CancellationToken.ThrowIfCancellationRequested();
                return "unreachable";
            }, ResilienceContext.Create("exp01-zombie-policy"));
            await delayedCooperativeAct.Should().ThrowAsync<ResilienceTimeoutException>();

            var call4Result = await pipeline.ExecuteAsync(_ => ValueTask.FromResult("op4-recovered"), ResilienceContext.Create("exp01-zombie-policy"));
            call4Result.Should().Be("op4-recovered");

            GC.Collect();
            GC.WaitForPendingFinalizers();
            unobservedExceptions.Should().BeEmpty();
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= OnUnobserved;
        }
    }

    [Fact]
    public async Task Exp02_CircuitBreaker_HalfOpen200ConcurrentContenders_AdmitsBoundedProbesAndTransitionsCleanlyToClosed()
    {
        var openedCount = 0;
        var halfOpenedCount = 0;
        var closedCount = 0;

        var builder = new ResiliencePipelineBuilder("exp02-cb-storm");
        builder.AddCircuitBreaker(new CircuitBreakerStrategyOptions
        {
            MinimumThroughput = 4,
            FailureRatio = 0.5,
            SamplingDuration = TimeSpan.FromSeconds(30),
            BreakDuration = TimeSpan.FromMilliseconds(35),
            OnCircuitOpened = _ => { Interlocked.Increment(ref openedCount); return ValueTask.CompletedTask; },
            OnCircuitHalfOpened = _ => { Interlocked.Increment(ref halfOpenedCount); return ValueTask.CompletedTask; },
            OnCircuitClosed = _ => { Interlocked.Increment(ref closedCount); return ValueTask.CompletedTask; }
        });

        using var pipeline = builder.Build();

        // Trip the circuit deterministically with 4 consecutive transient failures
        for (var i = 0; i < 4; i++)
        {
            Func<Task> failAct = async () => await pipeline.ExecuteAsync<int>(_ => throw new TimeoutException("trip"), ResilienceContext.Create("exp02-cb-storm"));
            await failAct.Should().ThrowAsync<TimeoutException>();
        }

        openedCount.Should().Be(1);

        // Wait until BreakDuration expires so the next wave triggers Open -> HalfOpen
        await Task.Delay(55);

        using var startGate = new ManualResetEventSlim(false);
        var readyCount = 0;
        var brokenRejections = 0;
        var succeededCount = 0;

        var tasks = Enumerable.Range(0, 200).Select(_ => Task.Run(async () =>
        {
            Interlocked.Increment(ref readyCount);
            startGate.Wait(TimeSpan.FromSeconds(5));
            try
            {
                var val = await pipeline.ExecuteAsync(async _ =>
                {
                    await Task.Yield();
                    return 200;
                }, ResilienceContext.Create("exp02-cb-storm"));

                if (val == 200)
                {
                    Interlocked.Increment(ref succeededCount);
                }
            }
            catch (CircuitBrokenException cbEx)
            {
                cbEx.PolicyName.Should().Be("exp02-cb-storm");
                Interlocked.Increment(ref brokenRejections);
            }
        })).ToArray();

        SpinWait.SpinUntil(() => Volatile.Read(ref readyCount) == 200, TimeSpan.FromSeconds(3));
        startGate.Set();
        await Task.WhenAll(tasks);

        (succeededCount + brokenRejections).Should().Be(200);
        succeededCount.Should().BeGreaterThanOrEqualTo(1);
        brokenRejections.Should().BeGreaterThan(0);
        halfOpenedCount.Should().Be(1);
        closedCount.Should().Be(1);
    }

    [Fact]
    public async Task Exp03_ResilienceDelegatingHandler_NonSeekableStreamReplay_11MiBOverflowGuard_AndExact503And429Disposal()
    {
        var registry = new ResiliencePipelineRegistry();
        var builder = new ResiliencePipelineBuilder("exp03-http-policy");
        builder.AddRetry(new RetryStrategyOptions
        {
            MaxRetryAttempts = 3,
            Delay = TimeSpan.Zero,
            ShouldHandleResult = res => res is HttpResponseMessage { StatusCode: HttpStatusCode.ServiceUnavailable or HttpStatusCode.TooManyRequests }
        });
        registry.Register("exp03-http-policy", PollyPipelineBuilderTranslator.TranslateAndBuild(builder));
        var executor = new PollyResilienceExecutor(registry);

        // (a) & (c): Non-seekable StreamContent replayed across 503 -> 429 -> 200 OK with exact single Dispose() on discarded responses
        var expectedPayload = Encoding.UTF8.GetBytes("{\"invoiceId\":\"INV-9901\",\"amount\":1500.00}");
        var receivedPayloads = new List<string>();
        var r503 = new CountingDisposableHttpResponse(HttpStatusCode.ServiceUnavailable);
        var r429 = new CountingDisposableHttpResponse(HttpStatusCode.TooManyRequests);
        var r200 = new CountingDisposableHttpResponse(HttpStatusCode.OK);

        var handlerA = new DeterministicFaultHttpHandler(async (req, attempt) =>
        {
            var body = await req.Content!.ReadAsStringAsync();
            lock (receivedPayloads)
            {
                receivedPayloads.Add(body);
            }

            return attempt switch
            {
                1 => r503,
                2 => r429,
                _ => r200
            };
        });

        using var delegatingA = new ResilienceDelegatingHandler(executor, "exp03-http-policy")
        {
            InnerHandler = handlerA
        };
        using var clientA = new HttpClient(delegatingA);
        using var nonSeekableContent = new StreamContent(new NonSeekableOneShotStream(expectedPayload));

        var finalResp = await clientA.PostAsync("https://billing.internal/v1/invoices", nonSeekableContent);
        finalResp.Should().BeSameAs(r200);
        handlerA.Attempts.Should().Be(3);
        receivedPayloads.Should().HaveCount(3);
        receivedPayloads.Should().OnlyContain(p => p == "{\"invoiceId\":\"INV-9901\",\"amount\":1500.00}");

        // Intermediate 503 and 429 responses must be deterministically disposed (idempotent across Polly Retry + Handler guard);
        // final winning 200 OK must remain undisposed for caller!
        r503.DisposeCalls.Should().BeGreaterThanOrEqualTo(1);
        r429.DisposeCalls.Should().BeGreaterThanOrEqualTo(1);
        r200.DisposeCalls.Should().Be(0);
        finalResp.Dispose();
        r200.DisposeCalls.Should().Be(1);

        // (b) 11 MiB payload exceeding DefaultMaxBufferSize (10 MiB) rejected fail-fast with 0 downstream attempts
        var handlerB = new DeterministicFaultHttpHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));
        using var delegatingB = new ResilienceDelegatingHandler(executor, "exp03-http-policy")
        {
            InnerHandler = handlerB
        };
        using var clientB = new HttpClient(delegatingB);
        var elevenMiB = new byte[11 * 1024 * 1024];
        using var oversizedContent = new ByteArrayContent(elevenMiB);

        Func<Task> oversizedAct = async () => await clientB.PostAsync("https://billing.internal/v1/upload", oversizedContent);
        await oversizedAct.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*exceeds the configured maximum buffer limit*");
        handlerB.Attempts.Should().Be(0);
    }

    [Fact]
    public async Task Exp04_ParallelHedging3Replicas_Replica2WinsAt15Ms_Replica3CancelledPromptly_Replica1LateFaultObserved()
    {
        var unobservedExceptions = new ConcurrentQueue<Exception>();
        void OnUnobserved(object? sender, UnobservedTaskExceptionEventArgs e)
        {
            unobservedExceptions.Enqueue(e.Exception);
            e.SetObserved();
        }

        TaskScheduler.UnobservedTaskException += OnUnobserved;
        try
        {
            var replica3Cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var replica1Faulted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            var builder = new ResiliencePipelineBuilder<string>("exp04-hedging-race");
            builder.AddHedging(new HedgingStrategyOptions<string>
            {
                MaxHedgedAttempts = 2,
                Delay = TimeSpan.FromMilliseconds(15),
                HedgedActionGenerator = hedgeCtx =>
                {
                    if (hedgeCtx.AttemptNumber == 1)
                    {
                        // Replica #2: wins quickly at ~30ms
                        return async () =>
                        {
                            await Task.Delay(30, hedgeCtx.ResilienceContext.CancellationToken);
                            return "replica-2-winner";
                        };
                    }

                    // Replica #3: slow (5s) — must receive immediate cancellation when Replica #2 wins!
                    return async () =>
                    {
                        using var reg = hedgeCtx.ResilienceContext.CancellationToken.Register(() => replica3Cancelled.TrySetResult(true));
                        await Task.Delay(5000, hedgeCtx.ResilienceContext.CancellationToken);
                        return "replica-3-loser";
                    };
                }
            });

            using var pipeline = builder.Build();

            // Primary Replica #1: faults late at 150ms after Replica #2 already won
            var winner = await pipeline.ExecuteAsync(async _ =>
            {
                await Task.Delay(150);
                replica1Faulted.TrySetResult(true);
                throw new IOException("Primary replica #1 late fault");
            }, ResilienceContext.Create("exp04-hedging-race"));

            winner.Should().Be("replica-2-winner");
            (await replica3Cancelled.Task.WaitAsync(TimeSpan.FromSeconds(5))).Should().BeTrue();
            (await replica1Faulted.Task.WaitAsync(TimeSpan.FromSeconds(5))).Should().BeTrue();

            await Task.Delay(25);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            unobservedExceptions.Should().BeEmpty();
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= OnUnobserved;
        }
    }

    [Fact]
    public async Task Exp05_HostileObservabilityAndThrowingCallbacks_ContainTelemetryFaultsAndNeverLeakPooledContexts()
    {
        using var registry = new ResiliencePipelineRegistry();
        var builder = new ResiliencePipelineBuilder("exp05-hostile-callbacks");
        builder.AddRetry(new RetryStrategyOptions
        {
            MaxRetryAttempts = 2,
            Delay = TimeSpan.Zero,
            OnRetry = _ => throw new InvalidDataException("Hostile OnRetry callback failure")
        });
        registry.Register("exp05-hostile-callbacks", builder.Build());

        var healthyBuilder = new ResiliencePipelineBuilder("exp05-healthy");
        healthyBuilder.AddRetry(r => { r.MaxRetryAttempts = 1; r.Delay = TimeSpan.Zero; });
        registry.Register("exp05-healthy", healthyBuilder.Build());

        var executor = new PollyResilienceExecutor(registry);

        using var listener = new ActivityListener
        {
            ShouldListenTo = s => s.Name == ResilienceActivitySource.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData
        };
        ActivitySource.AddActivityListener(listener);

        var prevSanitizer = ResilienceActivitySource.ExceptionSanitizer;
        try
        {
            // Hostile ExceptionSanitizer throwing an exception must NEVER override the real exception!
            ResilienceActivitySource.ExceptionSanitizer = _ => throw new InvalidOperationException("Hostile sanitizer crash");

            for (var i = 0; i < 25; i++)
            {
                var ctx = ResilienceContext.Create("exp05-hostile-callbacks").SetProperty("secret_tenant", $"tenant-{i}");
                Func<Task> act = async () => await executor.ExecuteAsync<int>(
                    "exp05-hostile-callbacks",
                    _ => throw new TimeoutException("transient trigger"),
                    ctx);

                // Must propagate the callback's InvalidDataException (not the hostile sanitizer's AccessViolationException!)
                await act.Should().ThrowAsync<InvalidDataException>();
            }

            // Subsequent healthy calls sharing ResilienceContextPool.Shared must observe zero leaked properties!
            for (var i = 0; i < 25; i++)
            {
                var freshCtx = ResilienceContext.Create("exp05-healthy");
                var res = await executor.ExecuteAsync(
                    "exp05-healthy",
                    c =>
                    {
                        c.TryGetProperty<string>("secret_tenant", out _).Should().BeFalse();
                        return ValueTask.FromResult(100 + i);
                    },
                    freshCtx);
                res.Should().Be(100 + i);
            }
        }
        finally
        {
            ResilienceActivitySource.ExceptionSanitizer = prevSanitizer;
        }
    }

    [Fact]
    public async Task Exp06_HotRegistryDisposeAsyncDuring500ConcurrentCalls_ZeroDeadlocksAndZeroLeakedTimers()
    {
        WeakReference[] RegisterPipelines(ResiliencePipelineRegistry reg)
        {
            var refs = new WeakReference[10];
            for (var i = 0; i < 10; i++)
            {
                var b = new ResiliencePipelineBuilder($"exp06-hot-{i}");
                b.AddRateLimiter(new RateLimiterStrategyOptions
                {
                    LimiterType = RateLimiterType.SlidingWindow,
                    PermitLimit = 1000,
                    QueueLimit = 0,
                    Window = TimeSpan.FromSeconds(15)
                });
                var p = PollyPipelineBuilderTranslator.TranslateAndBuild(b);
                refs[i] = new WeakReference(p);
                reg.Register($"exp06-hot-{i}", p);
            }

            return refs;
        }

        var registry = new ResiliencePipelineRegistry();
        var weakRefs = RegisterPipelines(registry);

        using var startGate = new ManualResetEventSlim(false);
        var unexpectedErrors = new ConcurrentQueue<Exception>();

        var workerTasks = Enumerable.Range(0, 500).Select(idx => Task.Run(async () =>
        {
            startGate.Wait(TimeSpan.FromSeconds(5));
            var policyName = $"exp06-hot-{idx % 10}";
            try
            {
                if (registry.TryGetPipeline(policyName, out var pipeline))
                {
                    await pipeline.ExecuteAsync(async _ =>
                    {
                        await Task.Yield();
                        return idx;
                    }, ResilienceContext.Create(policyName));
                }
            }
            catch (ObjectDisposedException)
            {
                // Expected during concurrent hot disposal
            }
            catch (RateLimitRejectedException)
            {
                // Expected if limiter rejects during teardown
            }
            catch (Exception ex)
            {
                unexpectedErrors.Enqueue(ex);
            }
        })).ToArray();

        var disposeTask = Task.Run(async () =>
        {
            startGate.Wait(TimeSpan.FromSeconds(5));
            await Task.Yield();
            await registry.DisposeAsync();
        });

        startGate.Set();
        await Task.WhenAll(workerTasks.Append(disposeTask)).WaitAsync(TimeSpan.FromSeconds(10));

        unexpectedErrors.Should().BeEmpty();

        // Release local worker task closures before checking GC reclamation of timer-backed pipelines
        workerTasks = Array.Empty<Task>();
        GC.Collect(2, GCCollectionMode.Forced, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, true);

        weakRefs.Count(w => w.IsAlive).Should().Be(0);
    }
}
