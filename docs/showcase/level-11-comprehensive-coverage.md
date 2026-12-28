# Level 11: Comprehensive Public API Coverage Gate

## 1. Purpose (`Level11ComprehensiveCoverage.cs`)
`Level 11` serves as the exhaustive executable coverage gate verifying every remaining constructor, overload, property, registry lookup, configuration binder, health check, ASP.NET Core middleware, and direct Polly adapter alongside the semantic gate (`ShowcaseCoverageScanner --min-coverage 100`).

---

## 2. Verified Capabilities in `Level11ComprehensiveCoverage.cs`
1. **Global Factory & Compiler Hooks**: `ResiliencePipelineBuilder.SetPipelineFactory`, `SetTypedPipelineFactory<TResult>`, `SetTypedPipelineCompiler` (`ITypedPipelineCompiler`), and `PollyPipelineBuilderTranslator.TranslateAndBuild`.
2. **Bulkhead & Custom Policies**: `ResiliencePolicy.Configure`, `AddBulkhead`, and `AddConcurrencyLimiter` on both untyped and typed builders.
3. **Registry Lookups**: `ResiliencePipelineRegistry.Register`, `GetPipeline`, `GetPipeline<TResult>`, and `TryGetPipeline`.
4. **Context & Ambient Token Scope**: `ResilienceContext` 6-parameter constructor, `ResilienceContext.Create(policyName, attemptNumber, ct)`, `WithCancellationToken`, `SetProperty`, `CopyPropertiesTo`, `Properties`, and `ResilienceExecutionContextScope` (`SetCurrentToken`, `GetCurrentOrDefault`, `CurrentToken`, `HasCurrentToken`, `TokenScope` equality operators).
5. **Polly Adapters & Direct Executors**: `PollyContextAdapter` (`ToPollyContext`, `GetEcosystemContext`, `Return`), `PollyResiliencePipeline` / `PollyResiliencePipeline<TResult>` constructors, `ExecuteAsync` overloads, `DisposeAsync()`, and `PollyResilienceExecutor`.
6. **Classifiers & Options Binders**: `ResultRetryClassifier.RegisterDatabaseClassifier`, `ClassifyResult`, `ClearDatabaseClassifiers`, `BindRetryOptions`, `BindCircuitBreakerOptions`, `BindTimeoutOptions`, `BindRateLimiterOptions`, `ResilienceOptions.AddPolicy` & `AddPipeline<TResult>`.
7. **OpenTelemetry & Health Checks**: `ResilienceActivitySource` (`DefaultSanitize`, `SanitizeString`, `AttachRequestPayload`, `AttachResponsePayload`, `RecordException`), `ResilienceMeter` (`NormalizeOperationName`, `RecordCircuitBreakerRejection`), `AddCircuitBreakerCheck`, and `ResilienceCircuitBreakerHealthCheck.CheckHealthAsync`.
8. **ASP.NET Core & Exception Hierarchy**: `RequireResilience`, `UseResilience`, `ResilienceMiddleware.InvokeAsync`, `ResilienceException` base catch, and `ShowcaseAuditSummaryDto` serialized via `ShowcaseJsonContext`.
