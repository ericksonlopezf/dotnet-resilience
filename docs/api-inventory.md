# Public API Inventory: EricksonLopez.Resilience

> This root inventory mirrors the authoritative Showcase AST inventory at [`docs/showcase/api-inventory.md`](showcase/api-inventory.md).

See [`docs/showcase/api-inventory.md`](showcase/api-inventory.md) for the complete 9-column AST-extracted contract matrix across all 7 packages (`Abstractions`, `Core`, `Polly`, `DependencyInjection`, `Mediator`, `OpenTelemetry`, `AspNetCore`).

## Package Summary

| Package | Clean Architecture Layer | Target Framework | Public Types | Showcase Coverage |
|---|---|---|---|---|
| `EricksonLopez.Resilience.Abstractions` | L0 Foundation | `net10.0` | `IResilienceExecutor`, `IResiliencePipeline`, `IResiliencePipeline<TResult>`, `IResiliencePipelineBuilder`, `IResiliencePipelineRegistry`, `ResilienceContext`, `ResilienceExecutionContextScope`, `IErrorClassifier`, `IResultRetryClassifier`, `RetryabilityDecision`, 6 Exceptions, 13 Options/Contexts, 2 Enums, `IResiliencePolicy`, `ResiliencePolicy` | 100% (`Levels 00–11`) |
| `EricksonLopez.Resilience` | L2 Core | `net10.0` | `ITypedPipelineCompiler`, `ResiliencePipelineBuilder`, `ResiliencePipelineBuilder<TResult>`, `IDatabaseTransientClassifier`, `DbExceptionTransientClassifier`, `DelegateDatabaseTransientClassifier`, `ResultRetryClassifier`, `TransientExceptionClassifier`, `ResiliencePipelineBuilderExtensions`, `PassthroughResiliencePipeline`, `PassthroughResiliencePipeline<TResult>`, `ResiliencePipelineRegistry`, `ResiliencePolicyRegistry` | 100% (`Levels 00–11`) |
| `EricksonLopez.Resilience.Polly` | L4 Infrastructure | `net10.0` | `PollyContextAdapter`, `PollyResiliencePipeline`, `PollyResiliencePipeline<TResult>`, `PollyResilienceExecutor`, `PollyPipelineBuilderTranslator`, `PollyResilienceRegistration` | 100% (`Levels 00–11`) |
| `EricksonLopez.Resilience.DependencyInjection` | L3 Composition | `net10.0` | `ResilienceOptions`, `ResilienceServiceCollectionExtensions`, `ResilienceConfigurationExtensions` | 100% (`Levels 00–11`) |
| `EricksonLopez.Resilience.Mediator` | L3 CQRS Integration | `net10.0` | `IResilientRequest`, `ResiliencePipelineBehavior<TRequest, TResponse>`, `MediatorResilienceExtensions` | 100% (`Levels 04, 10`) |
| `EricksonLopez.Resilience.OpenTelemetry` | L3 Observability | `net10.0` | `ResilienceActivitySource`, `ResilienceMeter`, `OpenTelemetryResilienceExtensions` | 100% (`Levels 09–11`) |
| `EricksonLopez.Resilience.AspNetCore` | L3 Presentation & HTTP | `net10.0` | `AspNetCoreResilienceExtensions`, `CircuitBreakerHealthCheckExtensions`, `HttpClientResilienceExtensions`, `ResilienceEndpointFilter`, `ResilienceCircuitBreakerHealthCheck`, `ResilienceDelegatingHandler`, `ResilienceDelegatingHandlerOptions`, `ResilienceEndpointMetadata`, `ResilienceMiddleware` | 100% (`Levels 09, 11`) |
