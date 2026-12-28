# Native AOT & Trimming Compatibility

## 1. Native AOT & Trimming Mandate

`EricksonLopez.Resilience` is designed from the ground up to be **100% Native AOT & Trimming Compatible** on pure .NET 10 LTS (`net10.0`).

In `Directory.Build.props`:

```xml
<PropertyGroup>
  <IsAotCompatible Condition="'$(IsAotCompatible)' == ''">true</IsAotCompatible>
  <EnableTrimAnalyzer Condition="'$(EnableTrimAnalyzer)' == ''">true</EnableTrimAnalyzer>
  <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
</PropertyGroup>
```

---

## 2. Zero Reflection Design & Polly Engine Translation

Dynamic reflection and runtime code generation break Native AOT compilation. To ensure complete trimming safety:

1. **Polly Pipeline Translation**: Strategy configurations (`RetryStrategyOptions`, `CircuitBreakerStrategyOptions`, `TimeoutStrategyOptions`, `RateLimiterStrategyOptions`, `FallbackStrategyOptions<TResult>`, `HedgingStrategyOptions`, `HedgingStrategyOptions<TResult>`) are mapped directly using strongly-typed factory delegates and strongly-typed predicates.
2. **Context Passing**: `ResilienceContext` stores and retrieves state without reflection using type checks and direct property access.
3. **OpenTelemetry Semantics**: `ResilienceMeter` and `ResilienceActivitySource` use static .NET BCL `Meter` and `ActivitySource` APIs with static tag structures.
4. **Configuration Binding**: `ResilienceConfigurationExtensions` uses explicit scalar parsers (`int.TryParse`, `double.TryParse`, `TimeSpan.TryParse`) for numeric and time-span options (ADR-009). Enum-typed options (`BackoffType`, `RateLimiterType`) use `Enum.TryParse<T>` with compile-time-known generic parameters — AOT-compatible in .NET 10 via generic specialization, emitting zero IL2026/IL3050 trimming warnings.
5. **Database Exception Classification**: `DbExceptionTransientClassifier` inspects standard BCL `System.Data.Common.DbException` properties (`IsTransient`, `SqlState`, and `ErrorCode`) with **zero runtime reflection**, emitting zero `IL2026`/`IL2075`/`IL3050` warnings. Provider-specific exception predicates can also be registered in an AOT-safe manner via `ResultRetryClassifier.RegisterDatabaseClassifier(IDatabaseTransientClassifier)`.

---

## 3. Dedicated Native AOT Smoke Test Suite

To validate execution under CoreRT/ILC native compilation without test runner reflection interference, the dedicated project [`EricksonLopez.Resilience.AotSmokeTest`](../tests/EricksonLopez.Resilience.AotSmokeTest/EricksonLopez.Resilience.AotSmokeTest.csproj) compiles and executes as a standalone native binary:

```xml
<PropertyGroup>
  <OutputType>Exe</OutputType>
  <TargetFramework>net10.0</TargetFramework>
  <PublishAot>true</PublishAot>
  <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  <EnableTrimAnalyzer>true</EnableTrimAnalyzer>
  <IsAotCompatible>true</IsAotCompatible>
</PropertyGroup>
```

### Verification Command

```bash
dotnet publish tests/EricksonLopez.Resilience.AotSmokeTest/EricksonLopez.Resilience.AotSmokeTest.csproj \
    -c Release \
    -r linux-x64 \
    --self-contained \
    -o ./aot-output

./aot-output/EricksonLopez.Resilience.AotSmokeTest
```

### Verified Assertions (35 / 35 Passing Across All 7 Packages)
1. `ResilienceContext` invariants, property retrieval, and immutability (`Abstractions`).
2. `Result<T>`, `Error`, and reflection-free `DbExceptionTransientClassifier` retry classification (`Resilience`).
3. Polly pipeline retry execution, circuit breaker trip (`CircuitBrokenException`), and timeout rejections (`ResilienceTimeoutException`) (`Polly`).
4. Typed pipeline `FallbackStrategyOptions<TResult>`, `PassthroughResiliencePipeline.For<TResult>()`, parallel `HedgingStrategyOptions<TResult>` with `HedgedActionGenerator`, and `RateLimiterStrategyOptions.OnRejected`.
5. Dependency Injection registry compilation, keyed `IResiliencePipeline<TResult>`, and `ResilienceConfigurationExtensions` reflection-free binding (`DependencyInjection`).
6. Mediator `ResiliencePipelineBehavior` struct-continuation execution (`Mediator`).
7. OpenTelemetry `Meter`, `ActivitySource`, and `[GeneratedRegex]` credential sanitization (`OpenTelemetry`).
8. Outbound `ResilienceDelegatingHandler`, `ResilienceEndpointMetadata`, and `ResilienceCircuitBreakerHealthCheck` (`AspNetCore`).

Expected result: **0 Trimming Warnings (IL2026/IL3050), 0 AOT Compatibility Warnings, native executable exits with code 0**.
