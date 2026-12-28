# Changelog

All notable changes to the `EricksonLopez.Resilience` ecosystem will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [3.0.0] - 2026-12-28
### Breaking Changes

- **BC-010: `IResiliencePipeline`, `IResiliencePipeline<TResult>`, and `IResiliencePipelineRegistry` Inherit `IDisposable` and `IAsyncDisposable`**
  - **Component**: `IResiliencePipeline` (`src/EricksonLopez.Resilience.Abstractions/IResiliencePipeline.cs:12`), `IResiliencePipeline<TResult>` (`src/EricksonLopez.Resilience.Abstractions/IResiliencePipelineT.cs:13`), `IResiliencePipelineRegistry` (`src/EricksonLopez.Resilience.Abstractions/IResiliencePipelineRegistry.cs:11`), `ResiliencePipelineRegistry` (`src/EricksonLopez.Resilience/Registry/ResiliencePipelineRegistry.cs:49-300`)
  - **Previous State**: `IResiliencePipeline`, `IResiliencePipeline<TResult>`, and `IResiliencePipelineRegistry` did not inherit `IDisposable` or `IAsyncDisposable`, leaving rate-limiter and concurrency permits owned by underlying pipelines without a contract-level disposal lifecycle.
  - **Current State**: All three interfaces inherit `IDisposable` and `IAsyncDisposable` (implemented across `PollyResiliencePipeline`, `PollyResiliencePipeline<TResult>`, `PassthroughResiliencePipeline`, `PassthroughResiliencePipeline<TResult>`, and `ResiliencePipelineRegistry`, which throws `ObjectDisposedException` after disposal and aggregates inner disposal errors in `PollyResiliencePipeline.Dispose`). `IResiliencePipelineRegistry` provides default interface implementations for `Dispose`/`DisposeAsync`.
  - **Impact**: Compile-time breaking change (`CS0535`) for custom implementations or manual test doubles of `IResiliencePipeline` / `IResiliencePipeline<TResult>` lacking `Dispose()` and `DisposeAsync()`, and runtime `ObjectDisposedException` when accessing a disposed `ResiliencePipelineRegistry`.
  - **Migration**: Implement `Dispose()` and `DisposeAsync()` on any custom `IResiliencePipeline` or `IResiliencePipeline<TResult>` implementations, and avoid resolving pipelines from a disposed `ResiliencePipelineRegistry`.
    ```csharp
    using System.Threading;
    using System.Threading.Tasks;
    using EricksonLopez.Resilience;

    // Before: Interface did not inherit disposal lifecycle contracts
    // public class CustomPipeline : IResiliencePipeline { /* ExecuteAsync only */ }

    // After: Custom implementations must implement IDisposable and IAsyncDisposable
    public sealed class CustomPipeline : IResiliencePipeline
    {
        public ValueTask<TResult> ExecuteAsync<TResult>(System.Func<ResilienceContext, ValueTask<TResult>> operation, ResilienceContext context, CancellationToken cancellationToken = default) => operation(context);
        public ValueTask<TResult> ExecuteAsync<TResult>(System.Func<CancellationToken, ValueTask<TResult>> operation, CancellationToken cancellationToken = default) => operation(cancellationToken);
        public ValueTask ExecuteAsync(System.Func<ResilienceContext, ValueTask> operation, ResilienceContext context, CancellationToken cancellationToken = default) => operation(context);
        public ValueTask ExecuteAsync(System.Func<CancellationToken, ValueTask> operation, CancellationToken cancellationToken = default) => operation(cancellationToken);
        public void Dispose() { }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
    ```

- **BC-011: `ResilienceDelegatingHandler` Enforces `MaxBufferSize = 10 MB` on Buffered HTTP Request Bodies (`ADR-005` / `FINDING-SEC-001`)**
  - **Component**: `ResilienceDelegatingHandler` (`src/EricksonLopez.Resilience.AspNetCore/Http/ResilienceDelegatingHandler.cs:50-75`), `ResilienceDelegatingHandlerOptions` (`src/EricksonLopez.Resilience.AspNetCore/Http/ResilienceDelegatingHandlerOptions.cs:14-45`)
  - **Previous State**: `ResilienceDelegatingHandler.SendAsync` called `request.Content.LoadIntoBufferAsync()` without a maximum byte ceiling, allowing unbounded request payloads to exhaust process memory during retry buffering.
  - **Current State**: Enforces `ResilienceDelegatingHandlerOptions.MaxBufferSize` (default `10 * 1024 * 1024` = 10 MB, validated `> 0`) via `ContentLength` pre-check and `LoadIntoBufferAsync(maxBufferSize, cancellationToken)`, throwing `InvalidOperationException` when the request body exceeds `MaxBufferSize`.
  - **Impact**: Outbound HTTP requests with bodies larger than 10 MB routed through `ResilienceDelegatingHandler` throw `InvalidOperationException` by default.
  - **Migration**: Increase `ResilienceDelegatingHandlerOptions.MaxBufferSize` when registering the handler if larger buffered payloads are expected, or bypass `ResilienceDelegatingHandler` for large streaming uploads.
    ```csharp
    using EricksonLopez.Resilience.AspNetCore.Extensions;
    using Microsoft.Extensions.DependencyInjection;

    // Before: Unbounded buffer size allowed unbounded payload memory allocation
    // services.AddHttpClient("resilient-client").AddResiliencePolicy("my-policy");

    // After: Configure MaxBufferSize when buffered payloads exceed the 10 MB default ceiling
    services.AddHttpClient("resilient-client").AddResiliencePolicy("my-policy", static options =>
    {
        options.MaxBufferSize = 50 * 1024 * 1024;
    });
    ```

- **BC-012: `ResilienceActivitySource.ExceptionSanitizer` Non-Null Guarantee & Defense-in-Depth Redaction (`ADR-006` / `FINDING-SEC-002`)**
  - **Component**: `ResilienceActivitySource` (`src/EricksonLopez.Resilience.OpenTelemetry/ResilienceActivitySource.cs:38,94-170`)
  - **Previous State**: `ResilienceActivitySource.ExceptionSanitizer` had nullable type `Func<Exception, (string Message, string StackTrace)>?` defaulting to `null`, writing raw `exception.Message` and stack traces onto OpenTelemetry spans unless customized.
  - **Current State**: Changed property type to non-nullable `Func<Exception, (string Message, string? StackTrace)>` defaulting to `DefaultSanitize` (assigning `null` resets to `DefaultSanitize` via `[AllowNull]`), AND applies defense-in-depth `SanitizeString(...)` scrubbing (`Password=[REDACTED]`, `Bearer [REDACTED]`, URI userinfo) even over custom sanitizer outputs.
  - **Impact**: Binary/source callers typing against `(string Message, string StackTrace)?` or expecting `ExceptionSanitizer == null` observe `Func<Exception, (string Message, string? StackTrace)>` and non-null `DefaultSanitize`, and OpenTelemetry spans redact embedded credentials by default.
  - **Migration**: Update custom delegates to return `(string Message, string? StackTrace)` and account for automatic `SanitizeString` scrubbing on span attributes.
    ```csharp
    using System;
    using EricksonLopez.Resilience.OpenTelemetry;

    // Before: Nullable ExceptionSanitizer defaulting to null exposed unredacted secrets
    // Func<Exception, (string Message, string StackTrace)>? old = ResilienceActivitySource.ExceptionSanitizer;

    // After: Non-null delegate with nullable StackTrace and automatic DefaultSanitize fallback
    ResilienceActivitySource.ExceptionSanitizer = static ex => (ex.GetType().Name, ex.StackTrace);
    ResilienceActivitySource.ExceptionSanitizer = null; // Resets to DefaultSanitize
    ```

- **BC-013: `ResilienceContext.AttemptNumber` Made Init-Only (`WithAttemptNumber` Copy-on-Write) (`ADR-001`)**
  - **Component**: `ResilienceContext` (`src/EricksonLopez.Resilience.Abstractions/ResilienceContext.cs:58-75,110`)
  - **Previous State**: `ResilienceContext.AttemptNumber` exposed a public mutable `set` accessor, risking cross-attempt race conditions when concurrent callers shared a context instance.
  - **Current State**: `AttemptNumber` is init-only (`{ get; init; } = 1`), paired with `WithAttemptNumber(int)` returning a copy-on-write snapshot and an explicit 6-parameter constructor accepting `attemptNumber`.
  - **Impact**: Binary/source breaking change (`CP0002` / `CS8852` on `set_AttemptNumber` removed) for callers assigning `context.AttemptNumber = n` after construction.
  - **Migration**: Replace post-construction assignment with `context = context.WithAttemptNumber(n);` or supply `attemptNumber` in the 6-argument constructor / object initializer.
    ```csharp
    using EricksonLopez.Resilience;

    // Before: Mutable AttemptNumber setter mutated context in place after construction
    var context = new ResilienceContext("orders-policy");
    // context.AttemptNumber = 2;

    // After: Immutable copy-on-write snapshot via WithAttemptNumber
    context = context.WithAttemptNumber(2);
    ```

- **BC-014: `ResilienceDelegatingHandler` Constructor Signature Updated for Buffering Options (`ADR-005`)**
  - **Component**: `ResilienceDelegatingHandler` (`src/EricksonLopez.Resilience.AspNetCore/Http/ResilienceDelegatingHandler.cs:26-40`)
  - **Previous State**: Exposed the 2-parameter constructor `ResilienceDelegatingHandler(IResilienceExecutor, string)`.
  - **Current State**: Replaced with `ResilienceDelegatingHandler(IResilienceExecutor, string, ResilienceDelegatingHandlerOptions? options = null)`.
  - **Impact**: Binary breaking change (`CP0002` on 2-parameter constructor) when referenced by pre-compiled `2.0.0` assemblies; source-compatible for recompiled callers omitting `options`.
  - **Migration**: Recompile against `3.0.0` or pass `ResilienceDelegatingHandlerOptions` explicitly when instantiating directly.
    ```csharp
    using EricksonLopez.Resilience;
    using EricksonLopez.Resilience.AspNetCore.Http;

    // Before: 2-parameter binary constructor
    // var handler = new ResilienceDelegatingHandler(executor, "orders-http");

    // After: Accepts optional ResilienceDelegatingHandlerOptions
    var handler = new ResilienceDelegatingHandler(executor, "orders-http", new ResilienceDelegatingHandlerOptions { MaxBufferSize = 10 * 1024 * 1024 });
    ```

- **BC-015: Pure `.NET 10 LTS` (`net10.0`) Target Framework Floor**
  - **Component**: All 7 shipping packages (`Directory.Build.props`)
  - **Previous State**: Multi-targeted `net8.0;net9.0;net10.0` with conditional `#if NET9_0_OR_GREATER` runtime polyfills, and used `NetArchTest.Rules` in architecture tests.
  - **Current State**: Targets pure `net10.0` (C# `14.0`, `AnalysisLevel=10.0-recommended`) with zero legacy polyfills, native `System.Threading.Lock` synchronization, and zero-dependency BCL `System.Reflection` architecture assertions.
  - **Impact**: Consuming applications must target `net10.0` or newer.
  - **Migration**: Upgrade consuming project `<TargetFramework>` to `net10.0`.
    ```csharp
    using System;
    using System.Runtime.InteropServices;

    // Before: Multi-targeted net8.0;net9.0;net10.0
    // <TargetFrameworks>net8.0;net9.0;net10.0</TargetFrameworks>

    // After: Pure .NET 10 LTS (net10.0) runtime floor
    if (!RuntimeInformation.FrameworkDescription.Contains(".NET 10", StringComparison.Ordinal))
    {
        throw new PlatformNotSupportedException("EricksonLopez.Resilience 3.0.0 requires .NET 10.0 or later.");
    }
    ```

- **BC-016: Downstream Ecosystem Major Dependency Upgrades (`EricksonLopez.Result` `4.0.0`, `EricksonLopez.Mediator` `3.0.0`)**
  - **Component**: `Directory.Packages.props`, `EricksonLopez.Resilience`, `EricksonLopez.Resilience.Mediator`
  - **Previous State**: Depended on `EricksonLopez.Result` `3.0.0` and `EricksonLopez.Mediator` `2.0.0` (and legacy `EricksonLopez.Mediator.Polly` existed in `Mediator` 2.x).
  - **Current State**: Upgraded package floors to `EricksonLopez.Result` `4.0.0` and `EricksonLopez.Mediator` `3.0.0` (which removed `EricksonLopez.Mediator.Polly` per `ADR-036`, consolidating Mediator resilience onto `EricksonLopez.Resilience.Mediator`).
  - **Impact**: Consuming applications pinned to `EricksonLopez.Result` `3.x` or `EricksonLopez.Mediator` `2.x` encounter NuGet dependency conflicts or binary incompatibilities.
  - **Migration**: Upgrade `EricksonLopez.Result` to `4.0.0` and `EricksonLopez.Mediator` to `3.0.0`, and replace `EricksonLopez.Mediator.Polly` with `EricksonLopez.Resilience.Mediator`. See `docs/migration-v3.md`.
    ```csharp
    using EricksonLopez.Resilience.Classification;
    using EricksonLopez.Result;

    // Before: Linked against Result 3.0.0 and Mediator 2.0.0
    // After: Targets Result 4.0.0 and Mediator 3.0.0 contracts directly
    Result<int> transientResult = Result.Failure<int>(Error.Create("Db.Busy", "Database busy", ErrorType.Unavailable));
    RetryabilityDecision decision = ResultRetryClassifier.Instance.ClassifyResult(transientResult);
    ```

- **BC-017: Zero-Reflection Database Exception Classification ([ADR-002](docs/decisions/adr-002-result-pattern-error-classification.md), [ADR-005](docs/decisions/adr-005-native-aot-and-trimming-compliance.md)) & Exception Taxonomy Shifts in `ResultRetryClassifier`**
  - **Component**: `ResultRetryClassifier` (`src/EricksonLopez.Resilience/Classification/ResultRetryClassifier.cs:17-75,144-245`), `DbExceptionTransientClassifier` (`src/EricksonLopez.Resilience/Classification/DbExceptionTransientClassifier.cs:12-45`)
  - **Previous State**: `ResultRetryClassifier` used reflection on arbitrary `Exception` properties (`.Number` / `.SqlState`) to recognize provider exceptions (SQL Server `1205`/`3960`, PostgreSQL `40P01`/`40001`, MySQL `1213`) without provider registrations, did not explicitly short-circuit `FileNotFoundException` / `DirectoryNotFoundException` or `AggregateException` poison-pills, and treated `OperationCanceledException` wrapping `TimeoutException` uniformly as `DoNotRetry`.
  - **Current State**: Eliminates runtime property reflection (`ADR-002`, `ADR-005`) and delegates database classification to zero-reflection `DbExceptionTransientClassifier` (`DbException.IsTransient`, `SqlState`, `ErrorCode`) plus explicit `IDatabaseTransientClassifier` registrations (`RegisterDatabaseClassifier`); classifies `FileNotFoundException` / `DirectoryNotFoundException` / `PathTooLongException` / `DriveNotFoundException` / `FileLoadException` as `DoNotRetry`, `OperationCanceledException` wrapping `TimeoutException` / `ResilienceTimeoutException` as `Retry`, and `AggregateException` containing any `DoNotRetry` inner exception as `DoNotRetry`.
  - **Impact**: Native AOT and standard builds with custom/legacy exception wrappers exposing `.Number` or `.SqlState` without deriving from `DbException` (with `IsTransient`/`SqlState`) or registering an `IDatabaseTransientClassifier` are no longer classified by reflection; timeout-wrapped cancellations now retry and missing-file / mixed-aggregate errors abort immediately.
  - **Migration**: Register an explicit `IDatabaseTransientClassifier` via `ResultRetryClassifier.RegisterDatabaseClassifier(...)` for custom provider exceptions not setting `DbException.IsTransient` or `SqlState`.
    ```csharp
    using System;
    using EricksonLopez.Resilience.Classification;

    // Before: ResultRetryClassifier reflected .Number / .SqlState properties implicitly
    // After: Register explicit AOT-safe classifiers for custom database exception properties
    ResultRetryClassifier.RegisterDatabaseClassifier(static ex => ex is TimeoutException);
    ```

- **BC-018: `AddStandardResilience` Wires `Result<T>` Classification into Circuit Breakers (`ShouldHandleResult`)**
  - **Component**: `ResiliencePipelineBuilderExtensions.AddStandardResilience` / `AddStandardResilience<TResult>` (`src/EricksonLopez.Resilience/Extensions/ResiliencePipelineBuilderExtensions.cs:75-115`)
  - **Previous State**: `AddStandardResilience()` and `AddStandardResilience<TResult>()` only wired `ResultRetryClassifier.Instance.ClassifyResult` into `RetryStrategyOptions.ShouldHandleResult`; `CircuitBreakerStrategyOptions.ShouldHandleResult` remained `null` (so transient `Result<T>` failures did not trip the circuit breaker).
  - **Current State**: Configures `CircuitBreakerStrategyOptions.ShouldHandleResult = static res => ResultRetryClassifier.Instance.ClassifyResult(res) == RetryabilityDecision.Retry` alongside retries.
  - **Impact**: Services returning frequent transient `Result.Failure` (`ErrorType.Unavailable` / `ErrorType.Infrastructure` / `ErrorRetryability.Transient`) through `AddStandardResilience()` pipelines now transition the circuit breaker to `Open` and throw `CircuitBrokenException`.
  - **Migration**: Ensure downstream callers handle `CircuitBrokenException` or override `CircuitBreakerStrategyOptions.ShouldHandleResult` via custom `AddCircuitBreaker(...)` builder configuration if only exceptions should trip the breaker.
    ```csharp
    using EricksonLopez.Resilience;
    using EricksonLopez.Resilience.Extensions;

    // Before: Repeated transient Result.Failure outcomes retried without tripping AddStandardResilience circuit breaker
    // After: AddStandardResilience trips circuit breaker on transient Result failures as well as exceptions
    var builder = new ResiliencePipelineBuilder("orders-pipeline").AddStandardResilience();
    ```

- **BC-019: Strict Enum Validation (`BackoffType`, `RateLimiterType`), Sliding-Window Minimum, and Unsupported Strategy Option Guards**
  - **Component**: `ResilienceStrategyValidator` (`src/EricksonLopez.Resilience/Builder/ResilienceStrategyValidator.cs:27,88`), `PollyPipelineBuilderTranslator` (`src/EricksonLopez.Resilience.Polly/Builders/PollyPipelineBuilderTranslator.cs:61,128,484`)
  - **Previous State**: `ResilienceStrategyValidator` accepted out-of-range integer casts to `BackoffType` / `RateLimiterType` and `SlidingWindow` windows `< 4 ticks` (failing downstream inside Polly), and `PollyPipelineBuilderTranslator` skipped unrecognized strategy option subtypes or threw Polly's `ValidationException`.
  - **Current State**: `ResilienceStrategyValidator` rejects undefined `BackoffType` / `RateLimiterType` enum values via `Enum.IsDefined` (`ResilienceConfigurationException`), `PollyPipelineBuilderTranslator` throws `ResilienceConfigurationException` for unsupported strategy option types and `SlidingWindow` `Window < 4 ticks` (`"SlidingWindow RateLimiter Window must be at least 4 ticks."`), and `CircuitBreakerStrategyOptions.BreakDuration` minimum was adjusted to `10 ms` (down from `500 ms`).
  - **Impact**: Invalid enum casts, sub-4-tick sliding windows, and unsupported custom strategy option instances fail fast with `ResilienceConfigurationException` instead of silently falling through or throwing raw `System.ComponentModel.DataAnnotations.ValidationException`.
  - **Migration**: Use defined `BackoffType` and `RateLimiterType` enum members, configure sliding windows `>= 4 ticks` (e.g., `TimeSpan.FromMilliseconds(100)`), and catch `ResilienceConfigurationException` at startup.
    ```csharp
    using System;
    using EricksonLopez.Resilience;
    using EricksonLopez.Resilience.Options;

    // Before: Undefined enum casts or unknown strategy options leaked or threw raw Polly ValidationException
    // After: Validates BackoffType and LimiterType eagerly with ResilienceConfigurationException
    var retry = new RetryStrategyOptions { BackoffType = BackoffType.Exponential, MaxRetryAttempts = 3 };
    var limiter = new RateLimiterStrategyOptions { LimiterType = RateLimiterType.SlidingWindow, Window = TimeSpan.FromSeconds(1), PermitLimit = 100 };
    ```

### Added
- `ResilienceDelegatingHandlerOptions`: Configurable `MaxBufferSize` (default 10 MB) for HTTP request retry buffering (`ADR-005`).
- `DelegateDatabaseTransientClassifier` & `IDatabaseTransientClassifier` (`ADR-008`): Pluggable reflection-free AOT-safe contract and implementation for classifying database deadlocks and transient provider exceptions.
- `ResilienceExecutionContextScope` (`ADR-001`): `AsyncLocal` execution scope isolating per-attempt `AttemptNumber` and properties across concurrent callers sharing a `ResilienceContext`.
- `ITypedPipelineCompiler`, `ITypedPolicyRegistration`, `NamedTypedPolicyRegistration`: Source-generated / AOT-safe typed pipeline compilation contracts, plus `ResilienceEndpointFilter` / `ResilienceEndpointExtensions` for Minimal API endpoints and `ILLink.Descriptors.xml`.

### Changed
- Relaxed `CircuitBreakerStrategyOptions.BreakDuration` validation minimum from `500 ms` to `10 ms` in `ResilienceStrategyValidator` to enable sub-second local test/circuit recovery profiles while preserving positive duration checks.
- Following `ADR-036` in `EricksonLopez.Mediator` `3.0.0` (which removed `EricksonLopez.Mediator.Polly`), `EricksonLopez.Resilience.Mediator` (`IResilientRequest`, `ResiliencePipelineBehavior<TRequest, TResponse>`, `AddResiliencePipelineBehavior()`) is now the single canonical Mediator resilience integration package (see `docs/migration-v3.md`).

## [2.0.0] - 2026-09-24

### Breaking Changes

- **BC-001: Removed Fallback to PassthroughResiliencePipeline in ResiliencePipelineBuilder.Build()**
  - **Component**: `ResiliencePipelineBuilder.Build` (`src/EricksonLopez.Resilience/Builder/ResiliencePipelineBuilder.cs:115-135`)
  - **Previous State**: Calling `builder.Build()` without registering an execution engine adapter (Polly) silently returned a `PassthroughResiliencePipeline(Name)` fallback instance.
  - **Current State**: Calling `builder.Build()` without an initialized engine throws `InvalidOperationException` with explicit remediation instructions.
  - **Impact**: Applications or standalone tests calling `builder.Build()` without initializing `EricksonLopez.Resilience.Polly`.
  - **Migration**: Initialize Polly before building pipelines by calling `PollyResilienceRegistration.Initialize()` or `services.AddEricksonLopezResilience()`. For unit tests desiring passthrough execution without resilience strategies, use `PassthroughResiliencePipeline.Instance` directly.
    ```csharp
    // Before: Silently returned passthrough pipeline without engine
    var pipeline = new ResiliencePipelineBuilder("orders").Build();

    // After: Initialize Polly engine or use PassthroughResiliencePipeline.Instance for tests
    PollyResilienceRegistration.Initialize();
    var pipeline = new ResiliencePipelineBuilder("orders").Build();
    ```

- **BC-002: Removed Fallback to PassthroughResiliencePipeline<TResult> in ResiliencePipelineBuilder<TResult>.Build()**
  - **Component**: `ResiliencePipelineBuilder<TResult>.Build` (`src/EricksonLopez.Resilience/Builder/ResiliencePipelineBuilderT.cs:115-135`)
  - **Previous State**: Calling `builder.Build()` on a typed builder without a registered typed compilation factory returned a `PassthroughResiliencePipeline<TResult>(builder.Name)` fallback instance.
  - **Current State**: Calling `builder.Build()` without an initialized typed factory throws `InvalidOperationException` with type details.
  - **Impact**: Applications or unit tests building typed pipelines without registering typed Polly adapters.
  - **Migration**: Register typed pipelines via `PollyResilienceRegistration.RegisterTypedPipeline<TResult>()` or DI `services.AddResiliencePipeline<TResult>()`. In unit test suites, instantiate `new PassthroughResiliencePipeline<TResult>(name)` directly.
    ```csharp
    // Before: Silently returned passthrough typed pipeline without factory
    var pipeline = new ResiliencePipelineBuilder<OrderResponse>("orders").Build();

    // After: Register typed pipeline factory or use test double
    PollyResilienceRegistration.RegisterTypedPipeline<OrderResponse>();
    var pipeline = new ResiliencePipelineBuilder<OrderResponse>("orders").Build();
    ```

- **BC-003: Enforced Minimum BreakDuration >= 500ms and NaN/Infinity Validation in ResilienceStrategyValidator**
  - **Component**: `ResilienceStrategyValidator.ValidateCircuitBreakerOptions` (`src/EricksonLopez.Resilience/Builder/ResilienceStrategyValidator.cs:55-95`)
  - **Previous State**: Any `BreakDuration > TimeSpan.Zero` (including sub-500ms durations like 50ms or 100ms) was permitted, and floating-point `NaN`/`Infinity` in `FailureRatio` were not checked.
  - **Current State**: `ResilienceStrategyValidator.ValidateCircuitBreakerOptions` throws `ResilienceConfigurationException` if `BreakDuration < TimeSpan.FromMilliseconds(500)` or if `FailureRatio` is `NaN` or `Infinity`.
  - **Impact**: Consumers or automated test suites configuring fast-recovering circuit breakers with `BreakDuration` under 500ms.
  - **Migration**: Update `CircuitBreakerStrategyOptions.BreakDuration` to at least `TimeSpan.FromMilliseconds(500)` and ensure `FailureRatio` is a finite number between 0.0 and 1.0.
    ```csharp
    // Before: Sub-500ms break duration was accepted
    var options = new CircuitBreakerStrategyOptions { BreakDuration = TimeSpan.FromMilliseconds(100) };

    // After: Enforces BreakDuration >= 500ms and finite FailureRatio
    var options = new CircuitBreakerStrategyOptions { BreakDuration = TimeSpan.FromMilliseconds(500) };
    ```

- **BC-004: Metric Tag resilience.tenant_id Omitted by Default to Prevent Cardinality Explosion**
  - **Component**: `ResilienceMeter` (`src/EricksonLopez.Resilience.OpenTelemetry/ResilienceMeter.cs:20-65`)
  - **Previous State**: `ResilienceMeter` unconditionally attached the `resilience.tenant_id` tag to all emitted metrics whenever `tenantId` was not null or empty.
  - **Current State**: `resilience.tenant_id` is omitted by default and gated behind `ResilienceMeter.IncludeTenantIdTag` (defaults to `false`).
  - **Impact**: Multi-tenant monitoring dashboards, Prometheus/Grafana queries, and alerting rules grouping by `resilience.tenant_id`.
  - **Migration**: Set `ResilienceMeter.IncludeTenantIdTag = true;` during application bootstrap if tenant-level metric dimension tracking is required.
    ```csharp
    // Before: resilience.tenant_id was emitted unconditionally
    // Telemetry automatically tagged all metrics with tenant ID

    // After: Explicitly enable tenant ID metric dimension if desired
    ResilienceMeter.IncludeTenantIdTag = true;
    ```

- **BC-005: Mandatory HTTP Request Body Buffering in ResilienceDelegatingHandler**
  - **Component**: `ResilienceDelegatingHandler.SendAsync` (`src/EricksonLopez.Resilience.AspNetCore/Http/ResilienceDelegatingHandler.cs:45-90`)
  - **Previous State**: `ResilienceDelegatingHandler.SendAsync` forwarded outbound `HttpRequestMessage` without buffering `request.Content`.
  - **Current State**: `SendAsync` invokes `await request.Content.LoadIntoBufferAsync(...)` before executing the resilient pipeline to enable safe payload replay on retries.
  - **Impact**: Outbound HTTP clients streaming large payloads (e.g. multi-gigabyte file uploads via `StreamContent`).
  - **Migration**: Ensure sufficient memory is available for buffered request content, or bypass `ResilienceDelegatingHandler` for streaming endpoints requiring non-buffered transfer.
    ```csharp
    // Before: Unbuffered request body could fail replay on subsequent retry attempts
    // HttpRequestMessage content forwarded directly without buffering

    // After: Request body buffered into memory before pipeline execution for retry replay
    // Automatically buffered up to MaxBufferSize (10 MB default)
    ```

- **BC-006: Generic Constraint new() Removed and Deferred DI Activation in AddResiliencePolicy<TPolicy>()**
  - **Component**: `ResilienceServiceCollectionExtensions.AddResiliencePolicy<TPolicy>` (`src/EricksonLopez.Resilience.DependencyInjection/ResilienceServiceCollectionExtensions.cs:60-95`)
  - **Previous State**: Method was constrained to `where TPolicy : class, IResiliencePolicy, new()` and executed `new TPolicy()` immediately during `ConfigureServices`.
  - **Current State**: Generic constraint `new()` removed and replaced with `[DynamicallyAccessedMembers(PublicConstructors)] TPolicy`. Registered as `services.AddSingleton<IResiliencePolicy, TPolicy>()` for constructor-injected DI resolution.
  - **Impact**: Callers relying on IL binary method signature compatibility or expecting immediate synchronous policy instantiation during registration.
  - **Migration**: Recompile consuming assemblies. Ensure any constructor dependencies required by `TPolicy` are registered in the DI service collection.
    ```csharp
    // Before: Required parameterless constructor and instantiated eagerly
    services.AddResiliencePolicy<CustomPolicy>(); // where CustomPolicy : new()

    // After: Supports constructor injection via DI container resolution
    services.AddResiliencePolicy<CustomPolicy>(); // resolved lazily with dependencies
    ```

- **BC-007: ResultRetryClassifier Classifies Database Deadlocks and Polly Timeout Rejections as Retryable**
  - **Component**: `ResultRetryClassifier` (`src/EricksonLopez.Resilience/Classification/ResultRetryClassifier.cs:45-130`)
  - **Previous State**: Database deadlocks (SQL Server 1205/3960, PostgreSQL 40P01/40001, MySQL 1213) and `Polly.Timeout.TimeoutRejectedException` returned `RetryabilityDecision.Undetermined`.
  - **Current State**: Evaluated as `RetryabilityDecision.Retry` by inspecting exception properties and type names (or pluggable `IDatabaseTransientClassifier`).
  - **Impact**: Workloads with non-idempotent database operations or pipelines that did not expect automated retry upon database deadlock or Polly timeout.
  - **Migration**: For non-idempotent database operations, customize the retry condition using `RetryStrategyOptions.ShouldHandleException` to exclude deadlock error numbers if manual compensation is required.
    ```csharp
    // Before: Deadlocks and timeouts returned RetryabilityDecision.Undetermined
    // Decision: RetryabilityDecision.Undetermined (not retried by default)

    // After: Deadlocks and Polly timeouts classified as RetryabilityDecision.Retry
    // Decision: RetryabilityDecision.Retry (automatically retried)
    ```

- **BC-008: Silent Omission of Retry Strategy in PollyPipelineBuilderTranslator When MaxRetryAttempts <= 0**
  - **Component**: `PollyPipelineBuilderTranslator` (`src/EricksonLopez.Resilience.Polly/Builders/PollyPipelineBuilderTranslator.cs:35-70`)
  - **Previous State**: Passing `MaxRetryAttempts <= 0` caused Polly to throw `ArgumentOutOfRangeException`.
  - **Current State**: `PollyPipelineBuilderTranslator` returns early without configuring a retry strategy if `MaxRetryAttempts <= 0`.
  - **Impact**: Consumers expecting an exception when configuring zero or negative retry attempts.
  - **Migration**: Explicitly specify `MaxRetryAttempts >= 1` when retry behavior is desired.
    ```csharp
    // Before: MaxRetryAttempts <= 0 threw ArgumentOutOfRangeException from Polly
    var options = new RetryStrategyOptions { MaxRetryAttempts = 0 };

    // After: MaxRetryAttempts <= 0 silently omits the retry strategy without throwing
    var options = new RetryStrategyOptions { MaxRetryAttempts = 3 };
    ```

- **BC-009: In-Place Mutation and Bi-Directional Synchronization of ResilienceContext State Across Execution**
  - **Component**: `PollyContextAdapter` (`src/EricksonLopez.Resilience.Polly/Adapters/PollyContextAdapter.cs:20-73`), `ResilienceContext` (`src/EricksonLopez.Resilience.Abstractions/ResilienceContext.cs:45-95`)
  - **Previous State**: `AttemptNumber` remained `1` inside executed operations, and custom properties modified inside execution delegates were not written back to the caller's context.
  - **Current State**: `AttemptNumber` is synchronized with the current retry attempt, and custom properties set during execution are copied back to the caller's `ResilienceContext`.
  - **Impact**: Consumers assuming `ResilienceContext` remains strictly immutable or unmutated after calling `pipeline.ExecuteAsync`.
  - **Migration**: Treat `AttemptNumber` and `Properties` as stateful across execution attempts. If complete context isolation is required, clone the context before execution.
    ```csharp
    // Before: AttemptNumber remained static (1) across retries
    // context.AttemptNumber == 1 on all retry attempts

    // After: AttemptNumber increments dynamically on each attempt
    // context.AttemptNumber reflects current attempt (1, 2, 3...)
    ```

### Added
- **EricksonLopez.Resilience.AspNetCore**:
  - `CircuitBreakerHealthCheckExtensions.AddCircuitBreakerCheck`: Extension method on `IHealthChecksBuilder` to register real-time circuit breaker health monitoring (`Healthy`, `Degraded`, `Unhealthy`).
  - `ResilienceCircuitBreakerHealthCheck`: `IHealthCheck` implementation monitoring circuit breaker state transitions.
- **EricksonLopez.Resilience**:
  - `PassthroughResiliencePipeline.Instance`: Static singleton property for unit testing without pipeline allocation.
  - `ResiliencePipelineBuilder<TResult>.AddDatabaseResilience`: Typed builder preset extension for database resilience.
- **EricksonLopez.Resilience.DependencyInjection**:
  - `ResilienceServiceCollectionExtensions.AddResiliencePolicy`: Overload accepting `Action<IResiliencePipelineBuilder, IServiceProvider>` providing dynamic access to `IServiceProvider`.
- **EricksonLopez.Resilience.OpenTelemetry**:
  - `ResilienceActivitySource.RecordException`: Helper to record structured exception telemetry on activities following OpenTelemetry semantic conventions.
  - `ResilienceActivitySource.ExceptionSanitizer`: Configurable delegate to redact sensitive information from recorded exception messages and stack traces.
  - `ResilienceMeter.RecordCircuitBreakerRejection`: New metric recording circuit breaker rejection count.
  - `ResilienceMeter.IncludeTenantIdTag`: Property controlling multi-tenant tag emission to avoid metric cardinality explosion.
- **EricksonLopez.Resilience.Abstractions**:
  - `ResilienceContext.WithCancellationToken`: Creates a context clone with an updated `CancellationToken` while preserving correlation metadata and custom properties.
  - `ResilienceContext.CopyPropertiesTo`: Public method for thread-safe property copying between contexts.
  - Explicit public constructors with XML documentation across all strategy options (`RetryStrategyOptions`, `CircuitBreakerStrategyOptions`, `TimeoutStrategyOptions`, `RateLimiterStrategyOptions`, `FallbackStrategyOptions<TResult>`, `HedgingStrategyOptions`, `HedgingStrategyOptions<TResult>`, `ResilienceOptions`, `ResiliencePipelineRegistry`, `ResiliencePolicyRegistry`, `ResultRetryClassifier`).
- **Documentation & Architecture**:
  - `ADR-020`: Memory Allocation Boundaries and Context Pooling Strategy — documents `ResilienceContext` per-execution instantiation design, Polly context pooling at the L4 layer, and allocation boundaries (~32–112 bytes per execution). Added on 2026-09-15 post-release as a retroactive architectural record.
  - `ADR-021`: PassthroughResiliencePipeline Static Instance Singleton — documents the decision to add the `Instance` static property to `PassthroughResiliencePipeline`, resolving the discrepancy between README unit testing examples and the actual API.

### Changed
- **NuGet & Package Discovery**:
  - Standardized and optimized `<PackageTags>` across all 7 NuGet packages and `Directory.Build.props`, establishing a clean hierarchical taxonomy (`dotnet;csharp;resilience;fault-tolerance;native-aot` as common ecosystem tags + dedicated package-specific tags).
  - Eliminated redundant synonyms (`.net`, `asp-net-core`, `di`), removed phantom feature tags (`middleware` in `AspNetCore` and `Mediator`), added missing implemented strategy and feature tags (`timeout` and `transient-fault-handling` in `Resilience`, `health-checks` and `minimal-apis` in `AspNetCore`, `clean-architecture` in `Abstractions` and `Mediator`), and replaced generic `pipeline` / `execution-engine` with canonical `resilience-pipeline`.
- **Documentation & Accuracy**:
  - `docs/aot.md`, `docs/decisions/adr-005-native-aot-and-trimming-compliance.md`, `docs/decisions/adr-009-aot-safe-configuration-binding.md`: Corrected description of enum configuration binding — `Enum.TryParse<T>` with compile-time-known types is used (AOT-compatible), not `switch` expressions.
  - `docs/aot.md`: Documents suppressed best-effort reflection in `ResultRetryClassifier.IsDatabaseDeadlockOrTransient` for ORM exception detection.

## [1.0.0] - 2026-08-29

### Added
- **EricksonLopez.Resilience.Abstractions**:
  - Core execution and pipeline contracts: `IResilienceExecutor`, `IResiliencePipeline`, `IResiliencePipeline<TResult>`, `IResiliencePipelineRegistry`, `IResiliencePolicy`, `IResiliencePipelineBuilder`.
  - Immutable `ResilienceContext` carrying operation names, correlation IDs, tenant IDs, attempt indices, cancellation tokens, and typed property bag.
  - Strongly-typed strategy options: `RetryStrategyOptions`, `CircuitBreakerStrategyOptions`, `TimeoutStrategyOptions`, `RateLimiterStrategyOptions`, `RateLimiterType` (`SlidingWindow`, `FixedWindow`, `TokenBucket`, `Concurrency`), `FallbackStrategyOptions<TResult>`, `FallbackContext`, `HedgingStrategyOptions`, `HedgingStrategyOptions<TResult>`.
  - Ecosystem exception hierarchy: `ResilienceException`, `ResiliencePolicyNotFoundException`, `ResilienceConfigurationException`, `ResilienceTimeoutException`, `CircuitBrokenException`, `RateLimitRejectedException`.
  - Error classification contracts: `IResultRetryClassifier`, `IErrorClassifier`, `RetryabilityDecision`.
- **EricksonLopez.Resilience**:
  - `ResultRetryClassifier` with rich evaluation of `Result<T>`, `ErrorRetryability` (`Transient` vs `Permanent`), `ErrorType` categories, and transient exception hierarchies.
  - `TransientExceptionClassifier` evaluating socket, HTTP, and timeout exceptions.
  - Fluent pipeline builders `ResiliencePipelineBuilder` and generic `ResiliencePipelineBuilder<TResult>` with validation constraints.
  - Pre-configured profiles: `AddStandardResilience()`, `AddDatabaseResilience()`, `AddResultRetry()`, `AddTimeout()`.
  - Testing helpers: `PassthroughResiliencePipeline` and `PassthroughResiliencePipeline<TResult>` for deterministic unit testing.
  - Registry abstractions: `ResiliencePipelineRegistry` and `ResiliencePolicyRegistry`.
- **EricksonLopez.Resilience.Polly**:
  - `PollyResiliencePipeline`, `PollyResiliencePipeline<TResult>`, and `PollyResilienceExecutor` translating ecosystem options into Polly v8+ execution engines.
  - `PollyPipelineBuilderTranslator` bridging fluent options to `Polly.ResiliencePipelineBuilder`.
  - `PollyContextAdapter` managing zero-allocation `ResilienceContext` mapping.
  - Exception translation mapping Polly exceptions (`TimeoutRejectedException`, `BrokenCircuitException`, `IsolatedCircuitException`, `RateLimiterRejectedException`) to first-party exceptions.
  - `PollyResilienceRegistration` enabling trim-safe registration for both untyped and typed pipelines.
- **EricksonLopez.Resilience.DependencyInjection**:
  - `AddEricksonLopezResilience()` and `AddResiliencePolicy()` extension methods with trim-safe automatic pipeline compilation.
  - AOT-safe configuration binders for `IConfigurationSection` (`AddResiliencePolicyFromConfiguration`, `BindRetryOptions`, `BindCircuitBreakerOptions`, `BindTimeoutOptions`, `BindRateLimiterOptions`). Scalar fields use reflection-free parsers; enum fields use `Enum.TryParse<T>` with compile-time known types (AOT-compatible in .NET 8+).
- **EricksonLopez.Resilience.Mediator**:
  - `IResilientRequest` marker contract.
  - Minimized-allocation struct-continuation `ResiliencePipelineBehavior<TRequest, TResponse>` (struct-constraint eliminates Boxing on continuation; resilient-path async wrapping incurs bounded async state machine allocation).
  - `AddResiliencePipelineBehavior()` DI extension.
- **EricksonLopez.Resilience.OpenTelemetry**:
  - Semantic metrics (`resilience.execution.duration`, `resilience.retry.attempts`, `resilience.circuit_breaker.state_changes`, `resilience.timeout.rejections`, `resilience.rate_limiter.rejections`).
  - Distributed tracing `ActivitySource` instrumentation with semantic span tags (`resilience.policy`, `resilience.operation`, `resilience.attempt`, `resilience.correlation_id`, `resilience.tenant_id`).
- **EricksonLopez.Resilience.AspNetCore**:
  - `ResilienceDelegatingHandler` and `AddResiliencePolicy()` for resilient HTTP clients.
  - `AddStandardResilienceHandler()` for turn-key HTTP client resilience configuration.
  - `RequireResilience()` endpoint metadata extension for ASP.NET Core Minimal APIs.
- **Testing, Verification & Governance**:
  - Multi-targeting .NET 8.0, .NET 9.0, and .NET 10.0 (`net8.0;net9.0;net10.0`).
  - Strong-named assemblies signed with official key (`EricksonLopez.snk`).
  - 10 test projects covering unit, integration, architecture, and Native AOT smoke testing (99 automated test executions per TFM).
  - 22 Native AOT assertions in standalone smoke test suite.
  - 95%+ Mutation score baseline across all 7 packages.
  - Architecture governance script (`scripts/verify-compliance.ps1`).
- **Documentation**:
  - 26 comprehensive kebab-case architectural reference guides in `docs/`.
  - 19 Architectural Decision Records (ADRs) in `docs/decisions/` (`ADR-001` through `ADR-019`).
  - 11 progressive showcase tutorials in `docs/showcase/` (`level-00` through `level-10`).

[Unreleased]: https://github.com/ericksonlopezf/dotnet-resilience/compare/v3.0.0...HEAD
[3.0.0]: https://github.com/ericksonlopezf/dotnet-resilience/compare/v2.0.0...v3.0.0
[2.0.0]: https://github.com/ericksonlopezf/dotnet-resilience/compare/v1.0.0...v2.0.0
[1.0.0]: https://github.com/ericksonlopezf/dotnet-resilience/releases/tag/v1.0.0
