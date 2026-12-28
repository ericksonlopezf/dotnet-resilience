// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading.RateLimiting;
using System.Threading.Tasks;
using EricksonLopez.Resilience.Classification;
using EricksonLopez.Resilience.Exceptions;
using EricksonLopez.Resilience.Polly.Adapters;
using EcoBuilder = EricksonLopez.Resilience.Builder;
using EcoOptions = EricksonLopez.Resilience.Options;
using global::Polly;

namespace EricksonLopez.Resilience.Polly.Builders;

/// <summary>
/// Provides methods to translate ecosystem resilience strategies into Polly v8 <see cref="global::Polly.ResiliencePipeline"/> instances.
/// </summary>
public static class PollyPipelineBuilderTranslator
{
    /// <summary>
    /// Translates an ecosystem <see cref="IResiliencePipelineBuilder"/> into a compiled <see cref="IResiliencePipeline"/> backed by Polly.
    /// </summary>
    /// <param name="builder">The ecosystem builder containing configured strategies.</param>
    /// <returns>A new <see cref="PollyResiliencePipeline"/> wrapping the Polly pipeline.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResilienceConfigurationException">Any configured strategy option is invalid or unsupported.</exception>
    public static IResiliencePipeline TranslateAndBuild(IResiliencePipelineBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var pollyBuilder = new global::Polly.ResiliencePipelineBuilder();
        var disposables = new List<IDisposable>();

        try
        {
            var orderedStrategies = builder.Strategies.OrderBy(s => s?.Order ?? 0).ToList();

            foreach (var strategy in orderedStrategies)
            {
                switch (strategy)
                {
                    case EcoOptions.TimeoutStrategyOptions timeoutOpt:
                        AddTimeout(pollyBuilder, timeoutOpt);
                        break;
                    case EcoOptions.RetryStrategyOptions retryOpt:
                        AddRetry(pollyBuilder, retryOpt);
                        break;
                    case EcoOptions.CircuitBreakerStrategyOptions cbOpt:
                        AddCircuitBreaker(pollyBuilder, cbOpt);
                        break;
                    case EcoOptions.RateLimiterStrategyOptions rlOpt:
                        AddRateLimiter(pollyBuilder, rlOpt, disposables);
                        break;
                    case EcoOptions.HedgingStrategyOptions hedgingOpt:
                        AddHedgingFallback(pollyBuilder, hedgingOpt);
                        break;
                    default:
                        throw new ResilienceConfigurationException(
                            $"Unsupported resilience strategy options type '{strategy?.GetType().FullName ?? "null"}' in pipeline '{builder.Name}'.");
                }
            }

            var compiledPipeline = pollyBuilder.Build();
            return new PollyResiliencePipeline(builder.Name, compiledPipeline, disposables);
        }
        catch (ValidationException ex)
        {
            DisposeTracked(disposables);
            throw new ResilienceConfigurationException(
                $"Invalid resilience pipeline configuration for '{builder.Name}': {ex.Message}", ex);
        }
        catch
        {
            DisposeTracked(disposables);
            throw;
        }
    }

    /// <summary>
    /// Translates a typed ecosystem <see cref="EcoBuilder.ResiliencePipelineBuilder{TResult}"/> into a compiled <see cref="IResiliencePipeline{TResult}"/> backed by Polly.
    /// </summary>
    /// <typeparam name="TResult">The result type of the pipeline.</typeparam>
    /// <param name="builder">The typed ecosystem builder containing configured strategies.</param>
    /// <returns>A new <see cref="PollyResiliencePipeline{TResult}"/> wrapping the typed Polly pipeline.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResilienceConfigurationException">Any configured strategy option is invalid or unsupported.</exception>
    public static IResiliencePipeline<TResult> TranslateAndBuild<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] TResult>(
        EcoBuilder.ResiliencePipelineBuilder<TResult> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var pollyBuilder = new global::Polly.ResiliencePipelineBuilder<TResult>();
        var disposables = new List<IDisposable>();

        try
        {
            var orderedStrategies = builder.Strategies.OrderBy(s => s?.Order ?? 0).ToList();

            foreach (var strategy in orderedStrategies)
            {
                switch (strategy)
                {
                    case EcoOptions.TimeoutStrategyOptions timeoutOpt:
                        AddTimeoutTyped(pollyBuilder, timeoutOpt);
                        break;
                    case EcoOptions.RetryStrategyOptions retryOpt:
                        AddRetryTyped(pollyBuilder, retryOpt);
                        break;
                    case EcoOptions.CircuitBreakerStrategyOptions cbOpt:
                        AddCircuitBreakerTyped(pollyBuilder, cbOpt);
                        break;
                    case EcoOptions.RateLimiterStrategyOptions rlOpt:
                        AddRateLimiterTyped(pollyBuilder, rlOpt, disposables);
                        break;
                    case EcoOptions.FallbackStrategyOptions<TResult> fbOpt:
                        AddFallbackTyped(pollyBuilder, fbOpt);
                        break;
                    case EcoOptions.HedgingStrategyOptions<TResult> hedgingTypedOpt:
                        AddHedgingParallel(pollyBuilder, hedgingTypedOpt);
                        break;
                    case EcoOptions.HedgingStrategyOptions hedgingUntypedOpt:
                        AddHedgingFallbackTyped(pollyBuilder, hedgingUntypedOpt);
                        break;
                    default:
                        throw new ResilienceConfigurationException(
                            $"Unsupported resilience strategy options type '{strategy?.GetType().FullName ?? "null"}' in typed pipeline '{builder.Name}'.");
                }
            }

            var compiledPipeline = pollyBuilder.Build();
            return new PollyResiliencePipeline<TResult>(builder.Name, compiledPipeline, disposables);
        }
        catch (ValidationException ex)
        {
            DisposeTracked(disposables);
            throw new ResilienceConfigurationException(
                $"Invalid typed resilience pipeline configuration for '{builder.Name}': {ex.Message}", ex);
        }
        catch
        {
            DisposeTracked(disposables);
            throw;
        }
    }

    internal static void DisposeTracked(List<IDisposable> disposables)
    {
        foreach (var disposable in disposables)
        {
            try
            {
                disposable.Dispose();
            }
            catch
            {
                // Suppress secondary disposal failures while unwinding a build exception.
            }
        }
    }

    private static void AddTimeout(global::Polly.ResiliencePipelineBuilder builder, EcoOptions.TimeoutStrategyOptions options) =>
        builder.AddTimeout(CreateTimeoutOptions(options));

    private static void AddTimeoutTyped<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] TResult>(global::Polly.ResiliencePipelineBuilder<TResult> builder, EcoOptions.TimeoutStrategyOptions options) =>
        builder.AddTimeout(CreateTimeoutOptions(options));

    private static global::Polly.Timeout.TimeoutStrategyOptions CreateTimeoutOptions(EcoOptions.TimeoutStrategyOptions options)
    {
        var pollyOptions = new global::Polly.Timeout.TimeoutStrategyOptions
        {
            TimeoutGenerator = _ => new ValueTask<TimeSpan>(options.Timeout),
            Name = options.Name
        };

        if (options.OnTimeout != null)
        {
            pollyOptions.OnTimeout = async args =>
            {
                var ecoCtx = ResolveLayerEcosystemContext(args.Context, options.Name ?? "Timeout");
                var timeoutContext = new EcoOptions.TimeoutContext(ecoCtx, options.Timeout);
                await options.OnTimeout(timeoutContext).ConfigureAwait(false);
            };
        }

        return pollyOptions;
    }

    private static void AddRetry(global::Polly.ResiliencePipelineBuilder builder, EcoOptions.RetryStrategyOptions options)
    {
        if (options.MaxRetryAttempts <= 0)
        {
            return;
        }

        var predicateBuilder = new PredicateBuilder().Handle<Exception>(ex =>
        {
            var mappedEx = MapInnerPollyException(ex, options.Name);
            return options.ShouldHandleException?.Invoke(mappedEx) ?? TransientExceptionClassifier.IsTransient(mappedEx);
        });

        if (options.ShouldHandleResult != null)
        {
            predicateBuilder.HandleResult(res => options.ShouldHandleResult(res));
        }

        var pollyOptions = new global::Polly.Retry.RetryStrategyOptions
        {
            MaxRetryAttempts = options.MaxRetryAttempts,
            Delay = options.Delay,
            MaxDelay = options.MaxDelay,
            BackoffType = MapBackoffType(options.BackoffType),
            UseJitter = options.BackoffType == EcoOptions.BackoffType.ExponentialWithJitter,
            Name = options.Name,
            ShouldHandle = predicateBuilder,
            OnRetry = args => HandleRetry(
                options,
                args.Context,
                args.AttemptNumber,
                args.RetryDelay,
                args.Outcome.Exception,
                args.Outcome.Result)
        };

        builder.AddRetry(pollyOptions);
    }

    private static void AddRetryTyped<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] TResult>(global::Polly.ResiliencePipelineBuilder<TResult> builder, EcoOptions.RetryStrategyOptions options)
    {
        if (options.MaxRetryAttempts <= 0)
        {
            return;
        }

        var predicateBuilder = new PredicateBuilder<TResult>().Handle<Exception>(ex =>
        {
            var mappedEx = MapInnerPollyException(ex, options.Name);
            return options.ShouldHandleException?.Invoke(mappedEx) ?? TransientExceptionClassifier.IsTransient(mappedEx);
        });

        if (options.ShouldHandleResult != null)
        {
            predicateBuilder.HandleResult(res => options.ShouldHandleResult(res));
        }

        var pollyOptions = new global::Polly.Retry.RetryStrategyOptions<TResult>
        {
            MaxRetryAttempts = options.MaxRetryAttempts,
            Delay = options.Delay,
            MaxDelay = options.MaxDelay,
            BackoffType = MapBackoffType(options.BackoffType),
            UseJitter = options.BackoffType == EcoOptions.BackoffType.ExponentialWithJitter,
            Name = options.Name,
            ShouldHandle = predicateBuilder,
            OnRetry = args => HandleRetry(
                options,
                args.Context,
                args.AttemptNumber,
                args.RetryDelay,
                args.Outcome.Exception,
                args.Outcome.Exception != null ? null : (object?)args.Outcome.Result)
        };

        builder.AddRetry(pollyOptions);
    }

    private static async ValueTask HandleRetry(
        EcoOptions.RetryStrategyOptions options,
        global::Polly.ResilienceContext context,
        int attemptNumber,
        TimeSpan retryDelay,
        Exception? exception,
        object? result)
    {
        var ecoCtx = ResolveLayerEcosystemContext(context, options.Name ?? "Retry");

        var failedAttemptNumber = attemptNumber + 1;
        var failedAttemptCtx = ecoCtx.WithAttemptNumber(failedAttemptNumber);

        try
        {
            if (options.OnRetry != null)
            {
                var mappedEx = MapInnerPollyException(exception, options.Name);
                var retryContext = new EcoOptions.RetryAttemptContext(
                    failedAttemptCtx,
                    failedAttemptNumber,
                    retryDelay,
                    mappedEx,
                    result);
                await options.OnRetry(retryContext).ConfigureAwait(false);
            }
        }
        finally
        {
            // Advance context AttemptNumber to 1-based index of the upcoming retry execution (2, 3, ..., N+1)
            var nextAttemptCtx = failedAttemptCtx.WithAttemptNumber(attemptNumber + 2);
            context.Properties.Set(PollyContextAdapter.EcosystemContextKey, nextAttemptCtx);
        }
    }

    private static DelayBackoffType MapBackoffType(EcoOptions.BackoffType backoffType) =>
        backoffType switch
        {
            EcoOptions.BackoffType.Constant => DelayBackoffType.Constant,
            EcoOptions.BackoffType.Linear => DelayBackoffType.Linear,
            _ => DelayBackoffType.Exponential
        };

    private static void AddCircuitBreaker(global::Polly.ResiliencePipelineBuilder builder, EcoOptions.CircuitBreakerStrategyOptions options)
    {
        var predicateBuilder = new PredicateBuilder().Handle<Exception>(ex =>
        {
            var mappedEx = MapInnerPollyException(ex, options.Name);
            return options.ShouldHandleException?.Invoke(mappedEx) ?? TransientExceptionClassifier.IsTransient(mappedEx);
        });

        if (options.ShouldHandleResult != null)
        {
            predicateBuilder.HandleResult(res => options.ShouldHandleResult(res));
        }

        var pollyOptions = new global::Polly.CircuitBreaker.CircuitBreakerStrategyOptions
        {
            FailureRatio = options.FailureRatio,
            MinimumThroughput = options.MinimumThroughput,
            SamplingDuration = TimeSpan.FromTicks(Math.Max(options.SamplingDuration.Ticks, TimeSpan.FromMilliseconds(500).Ticks)),
            BreakDurationGenerator = _ => new ValueTask<TimeSpan>(options.BreakDuration),
            Name = options.Name,
            ShouldHandle = predicateBuilder
        };

        if (options.OnCircuitOpened != null)
        {
            pollyOptions.OnOpened = args => HandleCircuitOpened(options, args.Context, args.BreakDuration, args.Outcome.Exception, args.IsManual);
        }
        if (options.OnCircuitClosed != null)
        {
            pollyOptions.OnClosed = args => HandleCircuitClosed(options, args.Context, args.Outcome.Exception);
        }
        if (options.OnCircuitHalfOpened != null)
        {
            pollyOptions.OnHalfOpened = args => HandleCircuitHalfOpened(options, args.Context);
        }

        builder.AddCircuitBreaker(pollyOptions);
    }

    private static void AddCircuitBreakerTyped<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] TResult>(global::Polly.ResiliencePipelineBuilder<TResult> builder, EcoOptions.CircuitBreakerStrategyOptions options)
    {
        var predicateBuilder = new PredicateBuilder<TResult>().Handle<Exception>(ex =>
        {
            var mappedEx = MapInnerPollyException(ex, options.Name);
            return options.ShouldHandleException?.Invoke(mappedEx) ?? TransientExceptionClassifier.IsTransient(mappedEx);
        });

        if (options.ShouldHandleResult != null)
        {
            predicateBuilder.HandleResult(res => options.ShouldHandleResult(res));
        }

        var pollyOptions = new global::Polly.CircuitBreaker.CircuitBreakerStrategyOptions<TResult>
        {
            FailureRatio = options.FailureRatio,
            MinimumThroughput = options.MinimumThroughput,
            SamplingDuration = TimeSpan.FromTicks(Math.Max(options.SamplingDuration.Ticks, TimeSpan.FromMilliseconds(500).Ticks)),
            BreakDurationGenerator = _ => new ValueTask<TimeSpan>(options.BreakDuration),
            Name = options.Name,
            ShouldHandle = predicateBuilder
        };

        if (options.OnCircuitOpened != null)
        {
            pollyOptions.OnOpened = args => HandleCircuitOpened(options, args.Context, args.BreakDuration, args.Outcome.Exception, args.IsManual);
        }
        if (options.OnCircuitClosed != null)
        {
            pollyOptions.OnClosed = args => HandleCircuitClosed(options, args.Context, args.Outcome.Exception);
        }
        if (options.OnCircuitHalfOpened != null)
        {
            pollyOptions.OnHalfOpened = args => HandleCircuitHalfOpened(options, args.Context);
        }

        builder.AddCircuitBreaker(pollyOptions);
    }

    internal static async ValueTask HandleCircuitOpened(
        EcoOptions.CircuitBreakerStrategyOptions options,
        global::Polly.ResilienceContext context,
        TimeSpan breakDuration,
        Exception? exception,
        bool isManual)
    {
        if (options.OnCircuitOpened != null)
        {
            var ecoCtx = ResolveOptionalLayerEcosystemContext(context);
            var mappedEx = MapInnerPollyException(exception, options.Name);
            var state = isManual ? EcoOptions.CircuitBreakerState.Isolated : EcoOptions.CircuitBreakerState.Open;
            var ctx = new EcoOptions.CircuitBreakerStateContext(
                ecoCtx,
                state,
                isManual ? null : breakDuration,
                mappedEx);
            await options.OnCircuitOpened(ctx).ConfigureAwait(false);
        }
    }

    private static async ValueTask HandleCircuitClosed(EcoOptions.CircuitBreakerStrategyOptions options, global::Polly.ResilienceContext context, Exception? exception)
    {
        if (options.OnCircuitClosed != null)
        {
            var ecoCtx = ResolveOptionalLayerEcosystemContext(context);
            var mappedEx = MapInnerPollyException(exception, options.Name);
            var ctx = new EcoOptions.CircuitBreakerStateContext(
                ecoCtx,
                EcoOptions.CircuitBreakerState.Closed,
                null,
                mappedEx);
            await options.OnCircuitClosed(ctx).ConfigureAwait(false);
        }
    }

    private static async ValueTask HandleCircuitHalfOpened(EcoOptions.CircuitBreakerStrategyOptions options, global::Polly.ResilienceContext context)
    {
        if (options.OnCircuitHalfOpened != null)
        {
            var ecoCtx = ResolveOptionalLayerEcosystemContext(context);
            var ctx = new EcoOptions.CircuitBreakerStateContext(
                ecoCtx,
                EcoOptions.CircuitBreakerState.HalfOpen);
            await options.OnCircuitHalfOpened(ctx).ConfigureAwait(false);
        }
    }

    private static void AddRateLimiter(global::Polly.ResiliencePipelineBuilder builder, EcoOptions.RateLimiterStrategyOptions options, List<IDisposable> disposables)
    {
        builder.AddRateLimiter(CreatePollyRateLimiterOptions(options, disposables));
    }

    private static void AddRateLimiterTyped<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] TResult>(global::Polly.ResiliencePipelineBuilder<TResult> builder, EcoOptions.RateLimiterStrategyOptions options, List<IDisposable> disposables)
    {
        builder.AddRateLimiter(CreatePollyRateLimiterOptions(options, disposables));
    }

    private static global::Polly.RateLimiting.RateLimiterStrategyOptions CreatePollyRateLimiterOptions(
        EcoOptions.RateLimiterStrategyOptions options,
        List<IDisposable> disposables)
    {
        var limiter = ResolveRateLimiter(options, disposables);
        var pollyOptions = new global::Polly.RateLimiting.RateLimiterStrategyOptions
        {
            Name = options.Name,
            RateLimiter = args => limiter.AcquireAsync(permitCount: 1, args.Context.CancellationToken)
        };

        if (options.OnRejected != null)
        {
            pollyOptions.OnRejected = async args =>
            {
                var ecoCtx = ResolveLayerEcosystemContext(args.Context, options.Name ?? "RateLimiter");
                TimeSpan? retryAfter = args.Lease.TryGetMetadata(MetadataName.RetryAfter, out TimeSpan metadataRetryAfter)
                    ? metadataRetryAfter
                    : null;
                var rateLimiterContext = new EcoOptions.RateLimiterContext(ecoCtx, retryAfter);
                await options.OnRejected(rateLimiterContext).ConfigureAwait(false);
            };
        }

        return pollyOptions;
    }

    private static RateLimiter ResolveRateLimiter(EcoOptions.RateLimiterStrategyOptions options, List<IDisposable> disposables)
    {
        if (options.CustomRateLimiter != null)
        {
            return options.CustomRateLimiter;
        }

        if (options.LimiterType == EcoOptions.RateLimiterType.SlidingWindow && options.Window.Ticks < 4)
        {
            throw new ResilienceConfigurationException("SlidingWindow RateLimiter Window must be at least 4 ticks.");
        }

        RateLimiter limiter = options.LimiterType switch
        {
            EcoOptions.RateLimiterType.FixedWindow => new FixedWindowRateLimiter(new FixedWindowRateLimiterOptions
            {
                PermitLimit = options.PermitLimit,
                QueueLimit = options.QueueLimit,
                Window = options.Window,
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst
            }),
            EcoOptions.RateLimiterType.Concurrency => new ConcurrencyLimiter(new ConcurrencyLimiterOptions
            {
                PermitLimit = options.PermitLimit,
                QueueLimit = options.QueueLimit,
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst
            }),
            EcoOptions.RateLimiterType.TokenBucket => new TokenBucketRateLimiter(new TokenBucketRateLimiterOptions
            {
                TokenLimit = options.PermitLimit,
                QueueLimit = options.QueueLimit,
                ReplenishmentPeriod = options.Window,
                TokensPerPeriod = options.PermitLimit,
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst
            }),
            _ => new SlidingWindowRateLimiter(new SlidingWindowRateLimiterOptions
            {
                PermitLimit = options.PermitLimit,
                QueueLimit = options.QueueLimit,
                Window = options.Window,
                SegmentsPerWindow = 4,
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst
            })
        };

        disposables.Add(limiter);
        return limiter;
    }

    private static ResilienceContext ResolveLayerEcosystemContext(global::Polly.ResilienceContext pollyContext, string fallbackName) =>
        PollyContextAdapter.GetEcosystemContext(pollyContext)?.WithCancellationToken(pollyContext.CancellationToken)
        ?? ResilienceContext.Create(fallbackName, pollyContext.CancellationToken);

    private static ResilienceContext? ResolveOptionalLayerEcosystemContext(global::Polly.ResilienceContext pollyContext) =>
        PollyContextAdapter.GetEcosystemContext(pollyContext)?.WithCancellationToken(pollyContext.CancellationToken);

    [return: NotNullIfNotNull(nameof(ex))]
    private static Exception? MapInnerPollyException(Exception? ex, string? policyName)
    {
        if (ex is global::Polly.Timeout.TimeoutRejectedException or global::Polly.CircuitBreaker.IsolatedCircuitException or global::Polly.CircuitBreaker.BrokenCircuitException or global::Polly.RateLimiting.RateLimiterRejectedException)
        {
            return PollyExceptionTranslator.Translate(ex, policyName ?? "Pipeline");
        }
        return ex;
    }

    private static void AddFallbackTyped<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] TResult>(global::Polly.ResiliencePipelineBuilder<TResult> builder, EcoOptions.FallbackStrategyOptions<TResult> options)
    {
        var predicateBuilder = new PredicateBuilder<TResult>().Handle<Exception>(ex =>
        {
            var mappedEx = MapInnerPollyException(ex, options.Name);
            if (options.ShouldHandleException != null)
            {
                return options.ShouldHandleException(mappedEx);
            }

            return mappedEx is CircuitBrokenException or RateLimitRejectedException
                || TransientExceptionClassifier.IsTransient(mappedEx);
        });

        if (options.ShouldHandleResult != null)
        {
            predicateBuilder.HandleResult(res => options.ShouldHandleResult(res));
        }

        var pollyOptions = new global::Polly.Fallback.FallbackStrategyOptions<TResult>
        {
            Name = options.Name,
            ShouldHandle = predicateBuilder,
            FallbackAction = async args =>
            {
                var ecoCtx = ResolveLayerEcosystemContext(args.Context, options.Name ?? "Fallback");

                var mappedEx = MapInnerPollyException(args.Outcome.Exception, options.Name);
                object? failedResult = args.Outcome.Exception != null ? null : (object?)args.Outcome.Result;
                var fallbackCtx = new EcoOptions.FallbackContext(ecoCtx, mappedEx, failedResult);
                if (options.OnFallback != null)
                {
                    await options.OnFallback(fallbackCtx).ConfigureAwait(false);
                }

                var fallbackResult = options.FallbackAction != null
                    ? await options.FallbackAction(fallbackCtx).ConfigureAwait(false)
                    : default!;
                return Outcome.FromResult(fallbackResult);
            }
        };

        builder.AddFallback(pollyOptions);
    }

    private static void AddHedgingParallel<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] TResult>(
        global::Polly.ResiliencePipelineBuilder<TResult> builder,
        EcoOptions.HedgingStrategyOptions<TResult> options)
    {
        var pollyOptions = new global::Polly.Hedging.HedgingStrategyOptions<TResult>
        {
            MaxHedgedAttempts = options.MaxHedgedAttempts,
            Delay = options.Delay,
            Name = options.Name,
            ShouldHandle = args =>
            {
                if (args.Outcome.Exception is OperationCanceledException)
                {
                    var isCallerCanceled = PollyContextAdapter.GetEcosystemContext(args.Context) is { CancellationToken.IsCancellationRequested: true };
                    return ValueTask.FromResult(!isCallerCanceled);
                }

                if (args.Outcome.Exception != null)
                {
                    var mappedEx = MapInnerPollyException(args.Outcome.Exception, options.Name);
                    var handled = options.ShouldHandleException?.Invoke(mappedEx)
                        ?? TransientExceptionClassifier.IsTransient(mappedEx);
                    return ValueTask.FromResult(handled);
                }

                if (options.ShouldHandleResult is { } shouldHandleResult)
                {
                    var handled = shouldHandleResult(args.Outcome.Result!);
                    return ValueTask.FromResult(handled);
                }

                return ValueTask.FromResult(false);
            }
        };

        if (options.HedgedActionGenerator != null)
        {
            pollyOptions.ActionGenerator = args =>
            {
                var baseEcoCtx = ResolveLayerEcosystemContext(args.PrimaryContext, options.Name ?? "Hedging");
                var branchEcoCtx = baseEcoCtx
                    .WithCancellationToken(args.ActionContext.CancellationToken)
                    .WithAttemptNumber(args.AttemptNumber + 1);
                args.ActionContext.Properties.Set(PollyContextAdapter.EcosystemContextKey, branchEcoCtx);

                var hedgeCtx = new EcoOptions.HedgingContext(branchEcoCtx, args.AttemptNumber);
                var customAction = options.HedgedActionGenerator(hedgeCtx);
                if (customAction == null)
                {
                    return () => args.Callback(args.ActionContext);
                }

                return async () =>
                {
                    using var scope = ResilienceExecutionContextScope.SetCurrentToken(args.ActionContext.CancellationToken);
                    try
                    {
                        var res = await customAction().ConfigureAwait(false);
                        return Outcome.FromResult(res);
                    }
                    catch (Exception ex)
                    {
                        return Outcome.FromException<TResult>(ex);
                    }
                };
            };
        }

        // Isolate the per-branch attempt context in ActionContext properties and report 1-based hedged attempt index
        pollyOptions.OnHedging = async args =>
        {
            var baseEcoCtx = ResolveLayerEcosystemContext(args.PrimaryContext, options.Name ?? "Hedging");
            var hedgedAttemptIndex = args.AttemptNumber + 1;
            var branchEcoCtx = baseEcoCtx
                .WithCancellationToken(args.ActionContext.CancellationToken)
                .WithAttemptNumber(args.AttemptNumber + 2);
            args.ActionContext.Properties.Set(PollyContextAdapter.EcosystemContextKey, branchEcoCtx);

            if (options.OnHedging != null)
            {
                var hedgeCtx = new EcoOptions.HedgingContext(branchEcoCtx, hedgedAttemptIndex);
                await options.OnHedging(hedgeCtx).ConfigureAwait(false);
            }
        };

        builder.AddHedging(pollyOptions);
    }

    private static void AddHedgingFallback(global::Polly.ResiliencePipelineBuilder builder, EcoOptions.HedgingStrategyOptions options)
    {
        var predicateBuilder = new PredicateBuilder().Handle<Exception>(ex =>
        {
            var mappedEx = MapInnerPollyException(ex, options.Name);
            return options.ShouldHandleException?.Invoke(mappedEx) ?? TransientExceptionClassifier.IsTransient(mappedEx);
        });

        if (options.ShouldHandleResult != null)
        {
            predicateBuilder.HandleResult(res => options.ShouldHandleResult(res));
        }

        var retryOptions = new global::Polly.Retry.RetryStrategyOptions
        {
            MaxRetryAttempts = options.MaxHedgedAttempts,
            Delay = options.Delay,
            BackoffType = DelayBackoffType.Constant,
            UseJitter = false,
            Name = options.Name ?? "Hedging",
            ShouldHandle = predicateBuilder
        };

        builder.AddRetry(retryOptions);
    }

    private static void AddHedgingFallbackTyped<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] TResult>(global::Polly.ResiliencePipelineBuilder<TResult> builder, EcoOptions.HedgingStrategyOptions options)
    {
        var predicateBuilder = new PredicateBuilder<TResult>().Handle<Exception>(ex =>
        {
            var mappedEx = MapInnerPollyException(ex, options.Name);
            return options.ShouldHandleException?.Invoke(mappedEx) ?? TransientExceptionClassifier.IsTransient(mappedEx);
        });

        if (options.ShouldHandleResult != null)
        {
            predicateBuilder.HandleResult(res => options.ShouldHandleResult(res));
        }

        var retryOptions = new global::Polly.Retry.RetryStrategyOptions<TResult>
        {
            MaxRetryAttempts = options.MaxHedgedAttempts,
            Delay = options.Delay,
            BackoffType = DelayBackoffType.Constant,
            UseJitter = false,
            Name = options.Name ?? "Hedging",
            ShouldHandle = predicateBuilder
        };

        builder.AddRetry(retryOptions);
    }
}
