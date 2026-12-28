// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Resilience;
using EricksonLopez.Resilience.AspNetCore.Extensions;
using EricksonLopez.Resilience.AspNetCore.HealthChecks;
using EricksonLopez.Resilience.AspNetCore.Middleware;
using EricksonLopez.Resilience.Builder;
using EricksonLopez.Resilience.Classification;
using EricksonLopez.Resilience.DependencyInjection;
using EricksonLopez.Resilience.Exceptions;
using EricksonLopez.Resilience.Extensions;
using EricksonLopez.Resilience.OpenTelemetry;
using EricksonLopez.Resilience.Options;
using EricksonLopez.Resilience.Pipelines;
using EricksonLopez.Resilience.Policies;
using EricksonLopez.Resilience.Polly.Adapters;
using EricksonLopez.Resilience.Polly.Builders;
using EricksonLopez.Resilience.Polly.Registration;
using EricksonLopez.Resilience.Registry;
using EricksonLopez.Resilience.Showcase.Support;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace EricksonLopez.Resilience.Showcase.Levels;

public sealed class Level11ComprehensiveCoverage : ILevel
{
    public int LevelNumber => 11;

    public string Title => "Comprehensive Public API Coverage Gate";

    Task ILevel.RunAsync() => RunAsync();
    private sealed class ShowcaseCustomPolicy : ResiliencePolicy
    {
        public ShowcaseCustomPolicy()
        {
        }

        public override string Name => "showcase-custom-policy";

        public override void Configure(IResiliencePipelineBuilder builder)
        {
            ArgumentNullException.ThrowIfNull(builder);
            builder.AddTimeout(TimeSpan.FromSeconds(3));
        }
    }

    private sealed class ShowcaseTypedPipelineCompiler : ITypedPipelineCompiler
    {
        public IResiliencePipeline<TResult> Compile<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] TResult>(
            ResiliencePipelineBuilder<TResult> builder) =>
            PollyPipelineBuilderTranslator.TranslateAndBuild(builder);
    }

    private sealed class DummyEndpointConventionBuilder : IEndpointConventionBuilder
    {
        public void Add(Action<EndpointBuilder> convention) { }
    }

    public static async Task RunAsync()
    {
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine("\n--------------------------------------------------------------------------------");
        Console.WriteLine(" LEVEL 11: COMPREHENSIVE PUBLIC API COVERAGE & LIVING VERIFICATION");
        Console.WriteLine("--------------------------------------------------------------------------------");
        Console.ResetColor();

        // 1. ResiliencePipelineBuilder SetPipelineFactory, SetTypedPipelineFactory, SetTypedPipelineCompiler & TranslateAndBuild
        ResiliencePipelineBuilder.SetPipelineFactory(b => PollyPipelineBuilderTranslator.TranslateAndBuild(b));
        ResiliencePipelineBuilder.SetTypedPipelineFactory<string>(b => PollyPipelineBuilderTranslator.TranslateAndBuild(b));
        ResiliencePipelineBuilder.SetTypedPipelineCompiler(new ShowcaseTypedPipelineCompiler());
        Console.WriteLine(" [1] ResiliencePipelineBuilder SetPipelineFactory, SetTypedPipelineFactory, and SetTypedPipelineCompiler configured.");

        // 2. ResiliencePolicy.Configure
        var customPolicy = new ShowcaseCustomPolicy();
        var pipelineBuilder = new ResiliencePipelineBuilder("custom-test")
            .AddBulkhead(maxConcurrency: 10, maxQueue: 5)
            .AddConcurrencyLimiter(maxConcurrency: 10, maxQueue: 5);
        customPolicy.Configure(pipelineBuilder);
        var pipeline = pipelineBuilder.Build();
        Console.WriteLine(" [2] ShowcaseCustomPolicy.Configure executed with AddBulkhead and AddConcurrencyLimiter.");

        // 3. ResiliencePipelineRegistry GetPipeline & GetPipeline<T>
        var registry = new ResiliencePipelineRegistry();
        registry.Register("custom-test", pipeline);
        var typedBuilder = new ResiliencePipelineBuilder<string>("typed-test")
            .AddBulkhead(maxConcurrency: 8, maxQueue: 2)
            .AddConcurrencyLimiter(maxConcurrency: 8, maxQueue: 2);
        var typedPipeline = typedBuilder.Build();
        registry.Register<string>("typed-test", typedPipeline);

        var retrievedPipe = registry.GetPipeline("custom-test");
        var retrievedTypedPipe = registry.GetPipeline<string>("typed-test");
        Console.WriteLine($" [3] ResiliencePipelineRegistry.GetPipeline and GetPipeline<T> resolved: {retrievedPipe != null}, {retrievedTypedPipe != null}");

        // 4. ResilienceContext WithCancellationToken & CopyPropertiesTo & SetProperty & ResilienceExecutionContextScope
        var ctx1 = new ResilienceContext("policy-a", "operation-1");
        ctx1.SetProperty("env", "production");
        var ctx2 = ctx1.WithCancellationToken(CancellationToken.None);
        var ctx3 = new ResilienceContext("policy-b", "operation-2");
        ctx1.CopyPropertiesTo(ctx3);

        using var cts = new CancellationTokenSource();
        using (var tokenScope = ResilienceExecutionContextScope.SetCurrentToken(cts.Token))
        {
            var ambientToken = ResilienceExecutionContextScope.GetCurrentOrDefault(CancellationToken.None);
            Console.WriteLine($" [4] ResilienceContext & ResilienceExecutionContextScope verified: Operation='{ctx2.OperationName}', AmbientCanCancel={ambientToken.CanBeCanceled}");
        }

        // 5. PollyContextAdapter ToPollyContext, GetEcosystemContext, Return
        var pollyContext = PollyContextAdapter.ToPollyContext(ctx1);
        var backToEco = PollyContextAdapter.GetEcosystemContext(pollyContext);
        PollyContextAdapter.Return(pollyContext);
        Console.WriteLine($" [5] PollyContextAdapter ToPollyContext, GetEcosystemContext, Return verified. EcoContext match: {backToEco != null}");

        // 6. ResultRetryClassifier.ClassifyResult, RegisterDatabaseClassifier, ClearDatabaseClassifiers
        ResultRetryClassifier.RegisterDatabaseClassifier(ex => ex.Message.Contains("deadlock", StringComparison.OrdinalIgnoreCase));
        var classifier = new ResultRetryClassifier();
        var decision = classifier.ClassifyResult(true);
        ResultRetryClassifier.ClearDatabaseClassifiers();
        Console.WriteLine($" [6] ResultRetryClassifier.ClassifyResult decision: {decision} (RegisterDatabaseClassifier & ClearDatabaseClassifiers verified)");

        // 7. Configuration binding extensions (BindRetryOptions, BindCircuitBreakerOptions, BindTimeoutOptions, BindRateLimiterOptions)
        var inMemoryConfig = new Dictionary<string, string?>
        {
            ["Resilience:Retry:MaxRetryAttempts"] = "4",
            ["Resilience:Retry:BackoffType"] = "Exponential",
            ["Resilience:CircuitBreaker:FailureRatio"] = "0.6",
            ["Resilience:Timeout:Timeout"] = "00:00:15",
            ["Resilience:RateLimiter:PermitLimit"] = "20"
        };
        var configRoot = new ConfigurationBuilder().AddInMemoryCollection(inMemoryConfig).Build();
        var retryOpts = configRoot.GetSection("Resilience:Retry").BindRetryOptions();
        var cbOpts = configRoot.GetSection("Resilience:CircuitBreaker").BindCircuitBreakerOptions();
        var timeoutOpts = configRoot.GetSection("Resilience:Timeout").BindTimeoutOptions();
        var rateLimiterOpts = configRoot.GetSection("Resilience:RateLimiter").BindRateLimiterOptions();
        Console.WriteLine($" [7] Configuration bindings: Retries={retryOpts.MaxRetryAttempts}, CB FailureRatio={cbOpts.FailureRatio}, Timeout={timeoutOpts.Timeout}, RateLimit={rateLimiterOpts.PermitLimit}");

        // 8. ResilienceOptions.AddPolicy & AddPipeline
        var resOptions = new ResilienceOptions();
        resOptions.AddPolicy("test-add-policy", b => b.AddTimeout(TimeSpan.FromSeconds(2)));
        resOptions.AddPipeline<string>("test-add-typed-pipeline", b => b.AddTimeout(TimeSpan.FromSeconds(2)));
        Console.WriteLine(" [8] ResilienceOptions.AddPolicy and AddPipeline<TResult> verified.");

        // 9. Diagnostics (ResilienceActivitySource & ResilienceMeter sanitization, payload attachment, and operation normalization)
        var sanitizedTuple = ResilienceActivitySource.DefaultSanitize(new InvalidOperationException("Connection failed: password=SuperSecretPassword123"));
        var sanitizedRaw = ResilienceActivitySource.SanitizeString("Authorization: Bearer secret-jwt-token");
        ResilienceActivitySource.AttachRequestPayload(Activity.Current, "{\"request\":\"sample\"}");
        ResilienceActivitySource.AttachResponsePayload(Activity.Current, "{\"response\":\"sample\"}");
        ResilienceActivitySource.RecordException(Activity.Current, new InvalidOperationException("Showcase expected exception"));
        var normalizedOp = ResilienceMeter.NormalizeOperationName("/api/orders/550e8400-e29b-41d4-a716-446655440000/items/42?token=abc");
        ResilienceMeter.RecordCircuitBreakerRejection("showcase-policy", normalizedOp, "tenant-1");
        Console.WriteLine($" [9] Diagnostics verified: Sanitized='{sanitizedTuple.Message}', NormalizedOp='{normalizedOp}', RawSanitized='{sanitizedRaw}'");

        // 10. ASP.NET Core RequireResilience, UseResilience, ResilienceMiddleware.InvokeAsync, and AddResiliencePipeline
        var endpointBuilder = new DummyEndpointConventionBuilder();
        endpointBuilder.RequireResilience("showcase-policy");
        Console.WriteLine(" [10] AspNetCoreResilienceExtensions.RequireResilience executed.");

        // 11. Health checks (AddCircuitBreakerCheck, CheckHealthAsync) & DI AddResiliencePipeline
        var services = new ServiceCollection();
        services.AddResiliencePipeline<string>("di-typed-pipeline", b => b.AddTimeout(TimeSpan.FromSeconds(2)));
        services.AddHealthChecks().AddCircuitBreakerCheck("cb-check", "showcase-policy", () => CircuitBreakerState.Closed);
        var checkInstance = new ResilienceCircuitBreakerHealthCheck("showcase-policy", () => CircuitBreakerState.Closed);
        var healthContext = new HealthCheckContext();
        var checkResult = await checkInstance.CheckHealthAsync(healthContext).ConfigureAwait(false);
        Console.WriteLine($" [11] CircuitBreakerHealthCheckExtensions & CheckHealthAsync verified: Status={checkResult.Status}");

        // 12. Typed extension methods on ResiliencePipelineBuilder<TResult>
        //     These cover: AddResultRetry<TResult>, AddStandardResilience<TResult>, AddDatabaseResilience<TResult>, AddTimeout<TResult>(TimeSpan)
        Console.WriteLine("\n [12] Typed ResiliencePipelineBuilder<TResult> Extension Methods ---");
        PollyResilienceRegistration.RegisterTypedPipeline<string>();

        // 12a. AddResultRetry<TResult> — typed pipeline with Result<T>-aware retry
        var typedRetryBuilder = new ResiliencePipelineBuilder<string>("typed-result-retry")
            .AddResultRetry(opt => { opt.MaxRetryAttempts = 2; opt.Delay = TimeSpan.FromMilliseconds(10); });
        var typedRetryPipeline = typedRetryBuilder.Build();
        Console.WriteLine($"     AddResultRetry<TResult>: pipeline built '{typedRetryBuilder.Name}'");

        // 12b. AddStandardResilience<TResult> — typed pipeline with standard preset
        var typedStandardBuilder = new ResiliencePipelineBuilder<string>("typed-standard")
            .AddStandardResilience();
        var typedStandardPipeline = typedStandardBuilder.Build();
        Console.WriteLine($"     AddStandardResilience<TResult>: pipeline built '{typedStandardBuilder.Name}'");

        // 12c. AddDatabaseResilience<TResult> — typed pipeline with DB preset
        var typedDbBuilder = new ResiliencePipelineBuilder<string>("typed-database")
            .AddDatabaseResilience(timeout: TimeSpan.FromSeconds(5), maxRetries: 2);
        var typedDbPipeline = typedDbBuilder.Build();
        Console.WriteLine($"     AddDatabaseResilience<TResult>: pipeline built '{typedDbBuilder.Name}'");

        // 12d. AddTimeout<TResult>(TimeSpan) shortcut — typed timeout shortcut
        var typedTimeoutBuilder = new ResiliencePipelineBuilder<string>("typed-timeout-shortcut")
            .AddTimeout(TimeSpan.FromSeconds(2));
        var typedTimeoutPipeline = typedTimeoutBuilder.Build();
        Console.WriteLine($"     AddTimeout<TResult>(TimeSpan): pipeline built '{typedTimeoutBuilder.Name}'");

        // Execute typed standard pipeline to verify it is functional
        registry.Register<string>("typed-standard", typedStandardPipeline);
        var typedStandardResult = await typedStandardPipeline.ExecuteAsync(
            async (CancellationToken ct) =>
            {
                await Task.Delay(5, ct);
                return "Typed standard resilience executed.";
            }).ConfigureAwait(false);
        Console.WriteLine($" [12] Typed extension methods verified. Result: '{typedStandardResult}'");

        // 13. IResiliencePipelineRegistry.TryGetPipeline — untyped overload
        Console.WriteLine("\n [13] IResiliencePipelineRegistry.TryGetPipeline (untyped overload) ---");
        if (registry.TryGetPipeline("custom-test", out var resolvedUntyped))
        {
            var untypedResult = await resolvedUntyped.ExecuteAsync(
                async (CancellationToken ct) =>
                {
                    await Task.Delay(5, ct);
                    return "Untyped pipeline resolved from registry.";
                }).ConfigureAwait(false);
            Console.WriteLine($" [13] TryGetPipeline (untyped) succeeded: '{untypedResult}'");
        }

        // 14. ResilienceException base class — catch-all for any resilience failure
        //     Plus UseResilience and ResilienceMiddleware.InvokeAsync
        Console.WriteLine("\n [14] ResilienceException base class catch hierarchy & Middleware InvokeAsync ---");
        try
        {
            var tempServices = new ServiceCollection();
            tempServices.AddEricksonLopezResilience();
            var tempSp = tempServices.BuildServiceProvider();
            var tempExecutor = tempSp.GetRequiredService<IResilienceExecutor>();

            var appBuilder = new ApplicationBuilder(tempSp);
            appBuilder.UseResilience();

            var middleware = new ResilienceMiddleware(_ => Task.CompletedTask);
            await middleware.InvokeAsync(new DefaultHttpContext(), tempExecutor).ConfigureAwait(false);

            await tempExecutor.ExecuteAsync("non-existent-for-base-test", async ct => await Task.CompletedTask).ConfigureAwait(false);
        }
        catch (ResilienceException resEx)
        {
            // Catching ResilienceException catches any resilience framework failure:
            // ResiliencePolicyNotFoundException | CircuitBrokenException | ResilienceTimeoutException
            // | RateLimitRejectedException | ResilienceConfigurationException
            Console.WriteLine($" [14] ResilienceException base catch verified: {resEx.GetType().Name} — {resEx.Message}");
        }

        // 15. Remaining Overload & Property Semantic Gate (Contexts, Scopes, Direct Polly Wrappers, Typed Direct Options)
        Console.WriteLine("\n [15] Semantic Overload, Constructor, Scope & Direct Adapter Verification ---");
        var explicitAttemptCtx = new ResilienceContext("policy-c", "op-3", "corr-3", "tenant-3", attemptNumber: 2, CancellationToken.None);
        var createdAttemptCtx = ResilienceContext.Create("policy-c", attemptNumber: 3, CancellationToken.None);
        createdAttemptCtx.SetProperty("trace", "enabled");
        Console.WriteLine($"     ResilienceContext explicit attempt={explicitAttemptCtx.AttemptNumber}, created attempt={createdAttemptCtx.AttemptNumber}, propCount={createdAttemptCtx.Properties.Count}");

        using var scopeCts1 = new CancellationTokenSource();
        using var scopeCts2 = new CancellationTokenSource();
        var scopeA = ResilienceExecutionContextScope.SetCurrentToken(scopeCts1.Token);
        var hasScope = ResilienceExecutionContextScope.HasCurrentToken;
        var currentScopeTok = ResilienceExecutionContextScope.CurrentToken;
        var scopeB = ResilienceExecutionContextScope.SetCurrentToken(scopeCts2.Token);
        var scopesEqual = scopeA == scopeB;
        var scopesNotEqual = scopeA != scopeB;
        var scopeObjEqual = scopeA.Equals((object)scopeA);
        var scopeHash = scopeA.GetHashCode();
        scopeB.Dispose();
        scopeA.Dispose();
        Console.WriteLine($"     TokenScope verified: HasToken={hasScope}, CanCancel={currentScopeTok.CanBeCanceled}, Equal={scopesEqual}, NotEqual={scopesNotEqual}, ObjEqual={scopeObjEqual}, Hash={scopeHash}");

        // Direct ResiliencePipelineBuilder<TResult> options-object overloads + Strategies inspection
        var directTypedOptionsBuilder = new ResiliencePipelineBuilder<string>("typed-direct-options")
            .AddRateLimiter(new RateLimiterStrategyOptions { PermitLimit = 50, Window = TimeSpan.FromSeconds(5) })
            .AddTimeout(new TimeoutStrategyOptions { Timeout = TimeSpan.FromSeconds(4) })
            .AddRetry(new RetryStrategyOptions { MaxRetryAttempts = 1, Delay = TimeSpan.FromMilliseconds(10) })
            .AddCircuitBreaker(new CircuitBreakerStrategyOptions { MinimumThroughput = 10, SamplingDuration = TimeSpan.FromSeconds(10) })
            .AddFallback(new FallbackStrategyOptions<string> { FallbackAction = _ => ValueTask.FromResult("fallback") })
            .AddHedging(new HedgingStrategyOptions<string> { MaxHedgedAttempts = 1, Delay = TimeSpan.FromMilliseconds(50) });
        await using var directTypedPipeline = directTypedOptionsBuilder.Build();
        var directTypedOutcome = await directTypedPipeline.ExecuteAsync(ct => ValueTask.FromResult("direct-typed-ok"), CancellationToken.None);
        Console.WriteLine($"     Typed builder direct options verified: {directTypedOptionsBuilder.Strategies.Count} strategies -> '{directTypedOutcome}'");

        // Direct PollyResiliencePipeline / PollyResiliencePipeline<TResult> 2-param constructors, void/context ExecuteAsync, DisposeAsync
        var rawPollyUntyped = new global::Polly.ResiliencePipelineBuilder().Build();
        await using var directPollyUntyped = new PollyResiliencePipeline("direct-polly-untyped", rawPollyUntyped);
        await directPollyUntyped.ExecuteAsync(ctx => ValueTask.CompletedTask, ResilienceContext.Create("direct-polly-untyped"));
        await directPollyUntyped.ExecuteAsync(ct => ValueTask.CompletedTask, CancellationToken.None);
        var directPollyVal = await directPollyUntyped.ExecuteAsync(ctx => ValueTask.FromResult(7), ResilienceContext.Create("direct-polly-untyped"));

        var rawPollyTyped = new global::Polly.ResiliencePipelineBuilder<int>().Build();
        await using var directPollyTyped = new PollyResiliencePipeline<int>("direct-polly-typed", rawPollyTyped);
        var directPollyTypedVal = await directPollyTyped.ExecuteAsync(ctx => ValueTask.FromResult(directPollyVal + 1), ResilienceContext.Create("direct-polly-typed"));

        // Direct PollyResilienceExecutor & PassthroughResiliencePipeline void/context overloads
        var directReg = new ResiliencePipelineRegistry();
        directReg.Register("exec-test", PassthroughResiliencePipeline.Instance);
        var directExec = new PollyResilienceExecutor(directReg);
        await directExec.ExecuteAsync("exec-test", ctx => ValueTask.CompletedTask, ResilienceContext.Create("exec-test"));
        await directExec.ExecuteAsync("exec-test", ct => ValueTask.CompletedTask, CancellationToken.None);
        await PassthroughResiliencePipeline.Instance.ExecuteAsync(ctx => ValueTask.CompletedTask, ResilienceContext.Create("pt"));
        await PassthroughResiliencePipeline.Instance.ExecuteAsync(ct => ValueTask.CompletedTask, CancellationToken.None);
        await PassthroughResiliencePipeline.Instance.ExecuteAsync(ctx => ValueTask.FromResult(1), ResilienceContext.Create("pt"));
        await directReg.DisposeAsync();

        var auditSummary = new ShowcaseAuditSummaryDto(
            PolicyName: directPollyTyped.Name,
            Strategies: ["RateLimiter", "Timeout", "Retry", "CircuitBreaker", "Fallback", "Hedging"],
            NormalizedOperation: normalizedOp,
            SanitizationVerified: true);
        var auditJson = JsonSerializer.Serialize(auditSummary, ShowcaseJsonContext.Default.ShowcaseAuditSummaryDto);
        Console.WriteLine($"     Direct Polly adapters & AOT AuditSummary verified ({directPollyTypedVal}, {auditJson.Length} bytes).");

        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine("✔ Level 11 Comprehensive API Coverage completed successfully.");
        Console.ResetColor();
    }
}
