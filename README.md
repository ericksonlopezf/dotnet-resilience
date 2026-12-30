# EricksonLopez.Resilience

Clean Architecture resilience & fault-tolerance library for .NET 10 LTS. 100% Native AOT, Polly v8 isolation, Result (ROP) error classification, and OpenTelemetry observability.

[![CI](https://img.shields.io/github/actions/workflow/status/ericksonlopezf/dotnet-resilience/ci.yml?branch=main&style=for-the-badge&logo=githubactions&logoColor=white&label=CI)](https://github.com/ericksonlopezf/dotnet-resilience/actions)
[![Coverage](https://img.shields.io/codecov/c/github/ericksonlopezf/dotnet-resilience?style=for-the-badge&logo=codecov&logoColor=white)](https://codecov.io/gh/ericksonlopezf/dotnet-resilience)
[![Quality Gate](https://img.shields.io/sonar/quality_gate/ericksonlopezf_dotnet-resilience?server=https%3A%2F%2Fsonarcloud.io&style=for-the-badge&logo=sonarcloud&logoColor=white)](https://sonarcloud.io/summary/new_code?id=ericksonlopezf_dotnet-resilience)
[![Mutation Score](https://img.shields.io/badge/Mutation_Score-97.49%25-brightgreen?style=for-the-badge&logo=stryker&logoColor=white)](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/ci-cd-quality.md)
[![NuGet](https://img.shields.io/nuget/v/EricksonLopez.Resilience?style=for-the-badge&logo=nuget&logoColor=white&color=512BD4)](https://www.nuget.org/packages/EricksonLopez.Resilience)
[![NuGet Downloads](https://img.shields.io/nuget/dt/EricksonLopez.Resilience?style=for-the-badge&logo=nuget&logoColor=white&color=004880)](https://www.nuget.org/packages/EricksonLopez.Resilience)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg?style=for-the-badge)](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET_10_LTS-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)](https://dotnet.microsoft.com)
[![NativeAOT](https://img.shields.io/badge/NativeAOT-Compatible-brightgreen?style=for-the-badge)](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot)

---

**EricksonLopez.Resilience** is a resilience and fault-tolerance library engineered for `.NET 10 LTS` (`net10.0`). Built upon Clean Architecture and Domain-Driven Design (DDD) principles, it decouples application and domain layers from third-party infrastructure engines (Polly v8+), integrates directly with `EricksonLopez.Result`, enforces transactional and concurrency safety across retry cycles, and maintains 100% Native AOT trimming compliance with zero-allocation telemetry.

---

## Table of Contents

- [What Problem It Solves](#-what-problem-it-solves)
  - [The Hidden Costs & Anti-Patterns of Traditional Resilience](#the-hidden-costs--anti-patterns-of-traditional-resilience)
  - [How EricksonLopez.Resilience Solves This](#how-ericksonlopezresilience-solves-this)
- [Key Features](#-key-features)
- [Ecosystem](#-ecosystem)
- [Documentation](#-documentation)
  - [Step-by-Step Interactive Showcase (Levels 00 to 11)](#-step-by-step-interactive-showcase-levels-00-to-11)
  - [Technical Reference & Architecture Guides](#-technical-reference--architecture-guides)
- [Installation](#-installation)
  - [1. Core Framework & Dependency Injection (Recommended)](#1-core-framework--dependency-injection-recommended)
  - [2. Optional Integration & Presentation Packages](#2-optional-integration--presentation-packages)
  - [3. Foundation Package (Domain & Application Layers)](#3-foundation-package-domain--application-layers)
- [Quick Start](#-quick-start)
  - [1. Service Registration & Policy Definition](#1-service-registration--policy-definition)
  - [2. Executing Operations in Application Services](#2-executing-operations-in-application-services)
  - [3. Reusable Strongly-Typed Policy Classes](#3-reusable-strongly-typed-policy-classes)
  - [4. Contextual Metadata & Telemetry Propagation](#4-contextual-metadata--telemetry-propagation)
- [Core Use Cases](#-core-use-cases)
  - [Use Case 1: Clean Architecture CQRS Handlers with Mediator](#use-case-1-clean-architecture-cqrs-handlers-with-mediator)
  - [Use Case 2: Multi-Step Domain Operations with Result-Aware Short-Circuiting](#use-case-2-multi-step-domain-operations-with-result-aware-short-circuiting)
  - [Use Case 3: Resilient Database Transactions with Idempotency & Fresh State](#use-case-3-resilient-database-transactions-with-idempotency--fresh-state)
  - [Use Case 4: Resilient Outbound HTTP Client with Distributed Tracing](#use-case-4-resilient-outbound-http-client-with-distributed-tracing)
  - [Use Case 5: Speculative Parallel Hedging for High-SLA Read Queries](#use-case-5-speculative-parallel-hedging-for-high-sla-read-queries)
  - [Use Case 6: Dynamic Policy Configuration from IConfiguration](#use-case-6-dynamic-policy-configuration-from-iconfiguration)
- [Configuration & Integrations](#-configuration--integrations)
  - [ASP.NET Core Minimal APIs & Endpoint Metadata](#aspnet-core-minimal-apis--endpoint-metadata)
  - [HttpClient Delegating Handlers](#httpclient-delegating-handlers)
  - [OpenTelemetry Metrics & Distributed Tracing](#opentelemetry-metrics--distributed-tracing)
  - [Mediator Pipeline Behavior](#mediator-pipeline-behavior)
  - [Reflection-Free Configuration Binders](#reflection-free-configuration-binders)
- [Testing & Quality](#-testing--quality)
  - [Zero-Overhead Unit Testing with PassthroughResiliencePipeline](#zero-overhead-unit-testing-with-passthroughresiliencepipeline)
  - [Mocking & Execution Verification](#mocking--execution-verification)
  - [Quality Gates & Mutation Testing](#quality-gates--mutation-testing)
- [Performance Benchmarks](#-performance-benchmarks)
  - [Primary Operations Benchmark](#primary-operations-benchmark)
- [Compatibility & Technical Matrix](#-compatibility--technical-matrix)
  - [Target Frameworks & Native AOT Support](#target-frameworks--native-aot-support)
  - [Resilience Strategy Execution Ordering](#resilience-strategy-execution-ordering)
- [Architecture & Design Principles](#-architecture--design-principles)
  - [Clean Architecture Layer Segregation](#clean-architecture-layer-segregation)
  - [Resilience Strategy Execution Sequence](#resilience-strategy-execution-sequence)
  - [Circuit Breaker State Machine](#circuit-breaker-state-machine)
- [Best Practices & Anti-Patterns](#-best-practices--anti-patterns)
- [Troubleshooting & Common Pitfalls](#-troubleshooting--common-pitfalls)
- [Part of the EricksonLopez Ecosystem](#-part-of-the-ericksonlopez-ecosystem)
- [Contributing](#-contributing)
  - [Local Development Setup](#local-development-setup)
- [License](#-license)

---

## 🎯 What Problem It Solves

### The Hidden Costs & Anti-Patterns of Traditional Resilience

1. **Architectural Coupling to Third-Party Libraries**: In conventional setups, Polly abstractions (`ResiliencePipeline`, `ResilienceContext`) leak directly into domain services, application handlers, and HTTP clients. This couples business rules to third-party APIs, makes unit testing difficult, and causes widespread breaking changes during major library upgrades.
2. **Exception-Only Retry Blindness**: Standard resilience engines only intercept thrown exceptions (`HttpRequestException`, `SqlException`). In modern Domain-Driven Design and Railway-Oriented Programming, errors are modeled as functional `Result<T>` returns. Traditional retries completely miss transient domain failures (e.g., `Result.Failure(Error.Unavailable)`), allowing transient infrastructure hiccups to fail unrecovered.
3. **Corrupted Transactions & Lost Idempotency on Retries**: Wrapping an entire transaction block inside a retry loop without resetting state causes retries on dirty, tracked entities in an invalid `DbContext`. Conversely, regenerating new idempotency keys per attempt creates duplicate downstream writes.
4. **Threadpool Starvation via Synchronous APIs**: Synchronous blocking APIs (`.Execute()`) in high-concurrency cloud microservices cause thread exhaustion, cascading latency spikes, and deadlocks.
5. **High Allocation Overhead & Reflection in Critical Paths**: Naive resilience wrappers create closures, box structs, and use reflection to bind configuration options, degrading GC performance and breaking Native AOT compilation.

### How EricksonLopez.Resilience Solves This

- **First-Party L0 Abstractions & Strict L4 Infrastructure Isolation**: Domain and application layers depend solely on lightweight, first-party interfaces (`IResilienceExecutor`, `IResiliencePipeline`, `ResilienceContext`). Polly v8+ is isolated as an interchangeable infrastructure adapter (`EricksonLopez.Resilience.Polly`).
- **Deep Result Pattern Integration (`ResultRetryClassifier`)**: Transparently inspects both exceptions and returned `Result<T>` values. Automatically classifies errors by `ErrorType` and `ErrorRetryability`, retrying transient infrastructure faults (`Unavailable`, `Infrastructure`) while short-circuiting permanent business rejections (`Validation`, `Conflict`, `Unauthorized`).
- **Transactional Boundary & Idempotency Safety**: Provides clear architectural patterns where each retry attempt initiates a fresh Unit of Work / database transaction while preserving the original distributed idempotency key and correlation context across attempts.
- **Pure Asynchronous ValueTask APIs**: Completely bans synchronous execution APIs ([ADR-006](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/decisions/adr-006-prohibition-of-synchronous-apis.md)), ensuring non-blocking execution across all pipelines and eliminating threadpool starvation risks.
- **100% Native AOT & Trimming Compliant**: Zero reflection on critical execution paths, engine context pooling via Polly's shared pool, struct-based Mediator continuation delegates, AOT-safe configuration binders, and reflection-free `DbException` (`IsTransient`, `SqlState`, `ErrorCode`) transient classification with strongly typed `IDatabaseTransientClassifier` extension hooks.

---

## ⚡ Key Features

- 🏛️ **Clean Architecture Layering**: Strict isolation between Foundation (L0), Core Application (L2), Integrations (L3), and Infrastructure Adapters (L4).
- 🔄 **Native Result<T> Error Classification**: Automatic evaluation of `Result<T>` error retryability alongside CLR exceptions via `ResultRetryClassifier`.
- 🚀 **100% Native AOT & Trimming Compliant**: Verified with `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>` and automated AOT smoke testing.
- 📊 **W3C Semantic Observability**: Native OpenTelemetry meters (`resilience.execution.duration`, `resilience.retry.attempts`) and distributed tracing spans (`Resilience.Execute`).
- 🔒 **Transaction & Concurrency Safe**: Preserves idempotency keys across retries while reloading fresh aggregate state on optimistic concurrency conflicts.
- 🧩 **Minimized-Allocation Mediator Integration**: Struct-continuation pipeline behavior for `EricksonLopez.Mediator` (`IResilientRequest`) eliminates boxing on the continuation struct.
- ⚡ **Pure ValueTask Execution**: High-throughput async pipelines optimized for zero synchronous thread blocking.
- 🛡️ **Comprehensive Strategy Catalog**: Retry with decorrelated exponential jitter, Circuit Breaker, Timeout, Rate Limiting (Concurrency, Sliding Window, Token Bucket, Fixed Window), Fallback, and Speculative Hedging.
- 🧪 **Enterprise Quality Gates**: 95%+ mutation test score baseline (Stryker.NET), deterministic BCL `System.Reflection` architecture rules enforcement, and automated compliance auditing.

---

## 📦 Ecosystem

The `EricksonLopez.Resilience` ecosystem is partitioned into modular, fine-grained packages targeting pure `.NET 10 LTS` (`net10.0`):

| Package | Version | Description |
|---|---|---|
| [`EricksonLopez.Resilience.Abstractions`](https://www.nuget.org/packages/EricksonLopez.Resilience.Abstractions) | [![NuGet](https://img.shields.io/nuget/v/EricksonLopez.Resilience.Abstractions?style=flat-square)](https://www.nuget.org/packages/EricksonLopez.Resilience.Abstractions) | L0 Foundation: Core contracts (`IResilienceExecutor`, `IResiliencePipeline`, `ResilienceContext`, Strategy Options) for clean domain/application isolation |
| [`EricksonLopez.Resilience`](https://www.nuget.org/packages/EricksonLopez.Resilience) | [![NuGet](https://img.shields.io/nuget/v/EricksonLopez.Resilience?style=flat-square)](https://www.nuget.org/packages/EricksonLopez.Resilience) | L2 Core: Fluent strategy builders, `ResultRetryClassifier`, `ResiliencePolicy` base class, and pipeline registries |
| [`EricksonLopez.Resilience.Polly`](https://www.nuget.org/packages/EricksonLopez.Resilience.Polly) | [![NuGet](https://img.shields.io/nuget/v/EricksonLopez.Resilience.Polly?style=flat-square)](https://www.nuget.org/packages/EricksonLopez.Resilience.Polly) | L4 Infrastructure: Polly v8+ execution engine adapter, pipeline translators, and exception mapping |
| [`EricksonLopez.Resilience.DependencyInjection`](https://www.nuget.org/packages/EricksonLopez.Resilience.DependencyInjection) | [![NuGet](https://img.shields.io/nuget/v/EricksonLopez.Resilience.DependencyInjection?style=flat-square)](https://www.nuget.org/packages/EricksonLopez.Resilience.DependencyInjection) | L3 Integration: Service registration extensions (`AddEricksonLopezResilience`) and reflection-free `IConfiguration` binders |
| [`EricksonLopez.Resilience.Mediator`](https://www.nuget.org/packages/EricksonLopez.Resilience.Mediator) | [![NuGet](https://img.shields.io/nuget/v/EricksonLopez.Resilience.Mediator?style=flat-square)](https://www.nuget.org/packages/EricksonLopez.Resilience.Mediator) | L3 Integration: Minimized-allocation struct-continuation `ResiliencePipelineBehavior` for `EricksonLopez.Mediator` (`IResilientRequest`) |
| [`EricksonLopez.Resilience.OpenTelemetry`](https://www.nuget.org/packages/EricksonLopez.Resilience.OpenTelemetry) | [![NuGet](https://img.shields.io/nuget/v/EricksonLopez.Resilience.OpenTelemetry?style=flat-square)](https://www.nuget.org/packages/EricksonLopez.Resilience.OpenTelemetry) | L3 Observability: W3C semantic metrics (`ResilienceMeter`) and distributed tracing instrumentation (`ResilienceActivitySource`) |
| [`EricksonLopez.Resilience.AspNetCore`](https://www.nuget.org/packages/EricksonLopez.Resilience.AspNetCore) | [![NuGet](https://img.shields.io/nuget/v/EricksonLopez.Resilience.AspNetCore?style=flat-square)](https://www.nuget.org/packages/EricksonLopez.Resilience.AspNetCore) | L3 Presentation: Minimal API `RequireResilience` endpoint metadata and resilient `HttpClient` delegating handlers |

---

## 📚 Documentation

> 🌐 **Official Portal & Landing Page:** [https://ericksonlopez.dev/libraries/resilience/](https://ericksonlopez.dev/libraries/resilience/)  
> 📖 **Conceptual Guides & API Reference:** [https://ericksonlopez.dev/docs/resilience/](https://ericksonlopez.dev/docs/resilience/) | [https://ericksonlopez.dev/api-reference/resilience/](https://ericksonlopez.dev/api-reference/resilience/)  
> 💻 **GitHub Documentation Hub:** [https://github.com/ericksonlopezf/dotnet-resilience/tree/main/docs](https://github.com/ericksonlopezf/dotnet-resilience/tree/main/docs)

### 🎓 Step-by-Step Interactive Showcase (Levels 00 to 11)

The repository provides an executable showcase (`samples/Showcase/`) covering progressive architectural levels (`--all` / `-a` for CI or interactive menu):

| Level | Topic | Description |
|---|---|---|
| [**Level 00**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/showcase/level-00-introduction.md) | **Architectural Introduction & Mental Model** | Core resilience concepts, Polly encapsulation, and mental models |
| [**Level 01**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/showcase/level-01-retry-and-circuit-breakers.md) | **Retry & Circuit Breakers** | Basic pipeline configuration, exponential jitter backoff, and circuit breaker |
| [**Level 02**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/showcase/level-02-rate-limiting-and-hedging.md) | **Rate Limiting, Config & Native AOT JSON** | Concurrency control, presets, `IConfigurationSection` binding, and `JsonSerializerContext` |
| [**Level 03**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/showcase/level-03-zero-allocation-aot.md) | **Real-World Use Cases & Result Pattern** | `Result<T>` classification (`Error.Unavailable` vs `Error.Validation`) and circuit breaking |
| [**Level 04**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/showcase/level-04-mediator-transactions.md) | **Mediator & Transactions** | Pipeline behaviors, `IResilientRequest`, and transactional boundaries |
| [**Level 05**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/showcase/level-05-processing-multitenancy.md) | **Multi-Tenancy Resilience** | Tenant-isolated execution contexts, `With*` immutable chains, and cancellation |
| [**Level 06**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/showcase/level-06-error-classification.md) | **Error Classification & Result** | Evaluating `Result<T>`, `ErrorType`, `ErrorRetryability`, and exception hierarchy |
| [**Level 07**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/showcase/level-07-scalability-benchmarks.md) | **Scalability & Performance** | High-throughput execution and pooled `PollyContextAdapter` mechanics |
| [**Level 08**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/showcase/level-08-custom-policies-typed-pipelines.md) | **Strongly-Typed Policies & Custom Classifiers** | `ResiliencePolicy`, `IResiliencePipeline<TResult>`, `PassthroughResiliencePipeline.For<T>()`, and `IDatabaseTransientClassifier` |
| [**Level 09**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/showcase/level-09-http-aspnetcore-opentelemetry.md) | **ASP.NET Core, HttpClient & OpenTelemetry** | `ResilienceDelegatingHandler`, `ResilienceEndpointFilter`, `ResilienceMeter`, and `ResilienceActivitySource` |
| [**Level 10**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/showcase/level-10-enterprise-architecture.md) | **Enterprise Architecture & Governance** | End-to-end Clean Architecture checkout flow with Native AOT snapshots |
| [**Level 11**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/showcase/level-11-comprehensive-coverage.md) | **Comprehensive Public API Coverage Gate** | Exhaustive verification of all public overloads, adapters, binders, and health checks |

### 📖 Technical Reference & Architecture Guides

- [**Showcase Public API Inventory**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/showcase/api-inventory.md) — Complete 9-column AST-extracted contract inventory across all 7 packages.
- [**Showcase Functional Map (Archetype II)**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/showcase/functional-map.md) — 5 formal invariant axes, per-transition contracts, and Mermaid 12 flows.
- [**Getting Started Guide**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/getting-started.md) — Quickstart, service registration, and core patterns.
- [**Architecture & Design Principles**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/architecture.md) — Layer segregation, execution pipelines, and invariants.
- [**Master Feature & Resilience Strategies Matrix**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/master-feature-matrix.md) — Capabilities matrix, backoff models, and transitions.
- [**API Reference Guide**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/api-reference.md) — Microsoft Learn-style documentation for all public types.
- [**Public API Inventory**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/api-inventory.md) — Exhaustive inventory of exported public types across all packages.
- [**Architectural Decision Records (ADRs)**](https://github.com/ericksonlopezf/dotnet-resilience/tree/main/docs/decisions) — ADRs documenting design rationale (ADR-001 to ADR-021).
- [**Resilience Policies Guide**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/policies.md) — Policy declaration, registries, and presets.
- [**Retry Strategy & Jitter**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/retry.md) — Backoff algorithms, jitter decorators, and retry conditions.
- [**Circuit Breaker Strategy**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/circuit-breaker.md) — State machine transitions, failure ratios, and break durations.
- [**Timeout Strategy**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/timeout.md) — SLA deadlines and cooperative cancellation.
- [**Rate Limiting Strategy**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/rate-limiting.md) — Concurrency, sliding window, token bucket, and fixed window limiters.
- [**Hedging Strategy**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/hedging.md) — Speculative execution for high-percentile latency reduction.
- [**Result Pattern Integration**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/result-integration.md) — `EricksonLopez.Result` classification and error handling.
- [**Mediator Pipeline Integration**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/mediator-integration.md) — Struct-continuation pipeline behaviors for CQRS.
- [**Idempotency & Resilience Integration**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/idempotency-integration.md) — Preserving idempotency keys across retries.
- [**Optimistic Concurrency & Resilience**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/concurrency-integration.md) — Aggregate reloads and concurrency conflict resolution.
- [**Transaction Boundaries & Resilience**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/transaction-integration.md) — Safe Unit of Work and transaction scoping.
- [**Outbox Pattern & Resilience**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/outbox-integration.md) — Reliable event publishing and retries.
- [**Observability & OpenTelemetry**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/observability.md) — Metrics, counters, and distributed tracing instrumentation.
- [**Dependency Injection & Configuration**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/dependency-injection.md) — Service registration and `IConfiguration` binders.
- [**ASP.NET Core Endpoint Resilience**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/aspnet-core.md) — Minimal API metadata and endpoint filters.
- [**Resilient HttpClient Integration**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/http-client.md) — Delegating handlers and HTTP policies.
- [**Testing Strategies & Verification**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/testing.md) — Unit testing with `PassthroughResiliencePipeline`.
- [**Framework Testing Roadmap**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/testing-roadmap.md) — Idempotent quality gate execution and mutation tracking.
- [**Performance & Allocation Benchmarks**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/performance.md) — Allocation profiles and BenchmarkDotNet setup.
- [**Native AOT & Trimming Compatibility**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/aot.md) — Trim-safety guarantees and smoke test architecture.
- [**CI/CD, Quality Gates & Build Engineering**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/ci-cd-quality.md) — Quality gates, CPM, and GitHub Actions workflows.
- [**Migration Guide: v2.0.0 to v3.0.0**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/migration-v3.md) — Breaking changes (`BC-010`–`BC-019`), `Result 4.0.0` / `Mediator 3.0.0` alignment, and historical `v2 -> v3` migration off removed `EricksonLopez.Mediator.Polly`.
- [**Migration Guide from Legacy Polly**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/migration.md) — Step-by-step migration path from Polly v7/v8.
- [**Cookbook: Production Recipes Collection**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/cookbook.md) — 19 ready-to-use production recipes.
- [**Frequently Asked Questions (FAQ)**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/faq.md) — Architectural clarifications and usage answers.
- [**Troubleshooting Guide**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/troubleshooting.md) — Common pitfalls and diagnostic resolutions.
- [**Packages & Compatibility Matrix**](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/packages.md) — Central package management and TFM versions.

---

## 📥 Installation

### 1. Core Framework & Dependency Injection (Recommended)

```bash
dotnet add package EricksonLopez.Resilience.DependencyInjection
```

> Transitive dependencies include `EricksonLopez.Resilience.Abstractions`, `EricksonLopez.Resilience`, and `EricksonLopez.Resilience.Polly`.

### 2. Optional Integration & Presentation Packages

```bash
# ASP.NET Core endpoint resilience & resilient HttpClient delegating handlers
dotnet add package EricksonLopez.Resilience.AspNetCore

# Low-allocation struct pipeline behavior for EricksonLopez.Mediator
dotnet add package EricksonLopez.Resilience.Mediator

# OpenTelemetry metrics and distributed tracing instrumentation
dotnet add package EricksonLopez.Resilience.OpenTelemetry
```

### 3. Foundation Package (Domain & Application Layers)

```bash
# Lightweight abstractions only (zero third-party dependencies)
dotnet add package EricksonLopez.Resilience.Abstractions
```

---

## 🚀 Quick Start

### 1. Service Registration & Policy Definition

Configure named resilience policies during application startup using fluent strategy builders:

```csharp
using System;
using EricksonLopez.Resilience.DependencyInjection;
using EricksonLopez.Resilience.Extensions;
using EricksonLopez.Resilience.Options;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();

// Register resilience framework and configure named policies
services.AddEricksonLopezResilience(options =>
{
    // Configure standard payment processing policy
    options.AddPolicy("payment-gateway-policy", builder =>
    {
        builder
            .AddTimeout(TimeSpan.FromSeconds(5))
            .AddResultRetry(opt =>
            {
                opt.MaxRetryAttempts = 3;
                opt.Delay = TimeSpan.FromMilliseconds(150);
                opt.BackoffType = BackoffType.ExponentialWithJitter;
            })
            .AddCircuitBreaker(opt =>
            {
                opt.FailureRatio = 0.5;
                opt.MinimumThroughput = 10;
                opt.SamplingDuration = TimeSpan.FromSeconds(30);
                opt.BreakDuration = TimeSpan.FromSeconds(15);
            });
    });
});
```

### 2. Executing Operations in Application Services

Inject `IResilienceExecutor` into application services and execute operations returning `Result<T>`:

```csharp
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Resilience;
using EricksonLopez.Result;

public sealed class PaymentApplicationService(
    IResilienceExecutor executor,
    IPaymentGatewayClient gatewayClient)
{
    public ValueTask<Result<PaymentReceipt>> ProcessPaymentAsync(
        PaymentCommand command,
        CancellationToken cancellationToken = default)
    {
        return executor.ExecuteAsync(
            "payment-gateway-policy",
            async ct => await gatewayClient.AuthorizeAndCaptureAsync(command, ct),
            cancellationToken);
    }
}
```

### 3. Reusable Strongly-Typed Policy Classes

Encapsulate resilience configurations into dedicated, testable domain policy classes:

```csharp
using System;
using EricksonLopez.Resilience;
using EricksonLopez.Resilience.DependencyInjection;
using EricksonLopez.Resilience.Extensions;
using EricksonLopez.Resilience.Options;
using EricksonLopez.Resilience.Policies;
using Microsoft.Extensions.DependencyInjection;

// Registration in Dependency Injection
services.AddResiliencePolicy<DatabaseResiliencePolicy>();

public sealed class DatabaseResiliencePolicy : ResiliencePolicy
{
    public override string Name => "database-policy";

    public override void Configure(IResiliencePipelineBuilder builder)
    {
        builder
            .AddTimeout(TimeSpan.FromSeconds(10))
            .AddRetry(opt =>
            {
                opt.MaxRetryAttempts = 3;
                opt.Delay = TimeSpan.FromMilliseconds(100);
                opt.BackoffType = BackoffType.ExponentialWithJitter;
            });
    }
}
```

### 4. Contextual Metadata & Telemetry Propagation

Propagate distributed tracing context, tenant IDs, and correlation IDs across retry loops:

```csharp
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Resilience;
using EricksonLopez.Result;

public sealed class OrderProcessingService(IResilienceExecutor executor, IOrderRepository repository)
{
    public ValueTask<Result<Order>> LoadOrderAsync(
        string orderId,
        string tenantId,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        var context = ResilienceContext.Create("database-policy", cancellationToken)
            .WithOperationName("LoadOrderAggregate")
            .WithTenantId(tenantId)
            .WithCorrelationId(correlationId);

        return executor.ExecuteAsync(
            "database-policy",
            async ctx =>
            {
                // ctx carries AttemptNumber, TenantId, CorrelationId into internal logs & traces
                return await repository.FindByIdAsync(orderId, ctx.CancellationToken);
            },
            context,
            cancellationToken);
    }
}
```

---

## 💡 Core Use Cases

### Use Case 1: Clean Architecture CQRS Handlers with Mediator

Attach resilience policies declaratively to CQRS commands/queries using `IResilientRequest` without polluting business logic:

```csharp
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Mediator;
using EricksonLopez.Resilience.Mediator.Contracts;
using EricksonLopez.Resilience.Mediator.Extensions;
using EricksonLopez.Result;
using Microsoft.Extensions.DependencyInjection;

// 1. Register Pipeline Behavior in Startup
services.AddResiliencePipelineBehavior();

// 2. Declare Resilient Command
public sealed record ProcessOrderCommand(string OrderId, decimal Amount)
    : ICommand<Result<OrderConfirmation>>, IResilientRequest
{
    public string ResiliencePolicy => "order-processing-policy";
}

// 3. Pure Business Handler (No Polly or Resilience dependencies)
public sealed class ProcessOrderCommandHandler(IOrderProcessor processor)
    : ICommandHandler<ProcessOrderCommand, Result<OrderConfirmation>>
{
    public async ValueTask<Result<OrderConfirmation>> Handle(
        ProcessOrderCommand request,
        CancellationToken cancellationToken)
    {
        return await processor.ExecuteAsync(request.OrderId, request.Amount, cancellationToken);
    }
}
```

### Use Case 2: Multi-Step Domain Operations with Result-Aware Short-Circuiting

Execute multi-step business pipelines where permanent validation errors short-circuit immediately, while transient infrastructure failures trigger retries:

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Resilience;
using EricksonLopez.Result;

public sealed class CustomerRegistrationService(
    IResilienceExecutor executor,
    ICustomerVerificationClient verificationClient,
    ICustomerRepository repository)
{
    public async ValueTask<Result<CustomerId>> RegisterCustomerAsync(
        RegisterCustomerDto dto,
        CancellationToken cancellationToken)
    {
        return await executor.ExecuteAsync(
            "customer-registration-policy",
            async ct =>
            {
                // Permanent business validation (ErrorType.Validation) -> Immediately short-circuits (No Retry)
                if (string.IsNullOrWhiteSpace(dto.TaxId))
                {
                    return Result<CustomerId>.Failure(Error.Validation("TaxId.Empty", "Tax ID is required."));
                }

                // Remote verification (Transient ErrorType.Unavailable) -> Triggers retry with jitter
                var verificationResult = await verificationClient.VerifyTaxIdAsync(dto.TaxId, ct);
                if (verificationResult.IsFailure)
                {
                    return Result<CustomerId>.Failure(verificationResult.Error);
                }

                var customer = Customer.Create(dto.Name, dto.TaxId);
                await repository.SaveAsync(customer, ct);

                return Result<CustomerId>.Success(customer.Id);
            },
            cancellationToken);
    }
}
```

### Use Case 3: Resilient Database Transactions with Idempotency & Fresh State

Preserve distributed idempotency keys while opening a fresh Unit of Work / database transaction on each attempt:

```csharp
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Resilience;
using EricksonLopez.Result;

public sealed class ResilientOrderDispatcher(
    IResilienceExecutor executor,
    IUnitOfWorkFactory uowFactory)
{
    public async ValueTask<Result<Unit>> DispatchOrderAsync(
        string orderId,
        string idempotencyKey,
        CancellationToken cancellationToken)
    {
        var context = ResilienceContext.Create("database-policy", cancellationToken)
            .WithCorrelationId(idempotencyKey);

        return await executor.ExecuteAsync(
            "database-policy",
            async ctx =>
            {
                // Always create a fresh Unit of Work per attempt to prevent dirty state tracking
                await using var uow = await uowFactory.CreateAsync(ctx.CancellationToken);

                // Reload aggregate state to avoid optimistic concurrency conflicts
                var order = await uow.Orders.GetByIdAsync(orderId, ctx.CancellationToken);
                if (order is null)
                {
                    return Result<Unit>.Failure(Error.NotFound("Order.NotFound", "Order does not exist."));
                }

                var dispatchResult = order.Dispatch();
                if (dispatchResult.IsFailure)
                {
                    return dispatchResult;
                }

                await uow.CommitAsync(ctx.CancellationToken);
                return Result<Unit>.Success(Unit.Value);
            },
            context,
            cancellationToken);
    }
}
```

### Use Case 4: Resilient Outbound HTTP Client with Distributed Tracing

Configure external third-party API integration with automatic timeout, circuit breaking, retry, and OpenTelemetry instrumentation:

```csharp
using System;
using EricksonLopez.Resilience.AspNetCore.Extensions;
using EricksonLopez.Resilience.DependencyInjection;
using EricksonLopez.Resilience.Extensions;
using EricksonLopez.Resilience.Options;
using Microsoft.Extensions.DependencyInjection;

services.AddEricksonLopezResilience(options =>
{
    options.AddPolicy("shipping-carrier-policy", builder =>
    {
        builder
            .AddTimeout(TimeSpan.FromSeconds(3))
            .AddRetry(opt =>
            {
                opt.MaxRetryAttempts = 3;
                opt.Delay = TimeSpan.FromMilliseconds(200);
                opt.BackoffType = BackoffType.ExponentialWithJitter;
            })
            .AddCircuitBreaker(opt =>
            {
                opt.FailureRatio = 0.5;
                opt.MinimumThroughput = 8;
                opt.SamplingDuration = TimeSpan.FromSeconds(20);
                opt.BreakDuration = TimeSpan.FromSeconds(30);
            });
    });
});

// Attach named resilience delegating handler to typed HttpClient
services.AddHttpClient<IShippingCarrierClient, ShippingCarrierClient>(client =>
{
    client.BaseAddress = new Uri("https://api.carrier.example.com/");
})
.AddResiliencePolicy("shipping-carrier-policy");
```

### Use Case 5: Speculative Parallel Hedging for High-SLA Read Queries

Execute parallel speculative requests against geo-distributed read replicas to eliminate P99 tail latency spikes:

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Resilience;
using EricksonLopez.Resilience.Builder;
using EricksonLopez.Resilience.Extensions;
using EricksonLopez.Resilience.Options;
using EricksonLopez.Result;

public sealed class GeoDistributedPricingQueryService
{
    private readonly IPriceReplicaClient _replicaClient;
    private readonly IResiliencePipeline<Result<PriceQuote>> _pipeline;

    public GeoDistributedPricingQueryService(IPriceReplicaClient replicaClient)
    {
        _replicaClient = replicaClient;
        _pipeline = new ResiliencePipelineBuilder<Result<PriceQuote>>("pricing-hedging-policy")
            .AddTimeout(TimeSpan.FromSeconds(2))
            .AddHedging(new HedgingStrategyOptions<Result<PriceQuote>>
            {
                MaxHedgedAttempts = 2,
                Delay = TimeSpan.FromMilliseconds(50), // Hedged attempt spawns if primary takes > 50ms
                ShouldHandleResult = result => result.IsFailure
            })
            .Build();
    }

    public async ValueTask<Result<PriceQuote>> GetLivePriceQuoteAsync(
        string symbol,
        CancellationToken cancellationToken)
    {
        return await _pipeline.ExecuteAsync(
            async ct => await _replicaClient.FetchPriceAsync(symbol, ct),
            cancellationToken);
    }
}
```

### Use Case 6: Dynamic Policy Configuration from IConfiguration

Allow DevOps and Site Reliability Engineering teams to tune retry counts, timeouts, and circuit breakers via `appsettings.json` without redeployment:

```json
{
  "Resilience": {
    "Policies": {
      "inventory-policy": {
        "Timeout": {
          "Timeout": "00:00:04"
        },
        "Retry": {
          "MaxRetryAttempts": 4,
          "Delay": "00:00:00.100",
          "BackoffType": "ExponentialWithJitter"
        },
        "CircuitBreaker": {
          "FailureRatio": 0.4,
          "MinimumThroughput": 10,
          "SamplingDuration": "00:00:30",
          "BreakDuration": "00:00:15"
        }
      }
    }
  }
}
```

```csharp
using EricksonLopez.Resilience.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

// Bind and register policy directly from configuration section
var policySection = configuration.GetSection("Resilience:Policies:inventory-policy");
services.AddResiliencePolicyFromConfiguration("inventory-policy", policySection);
```

---

## 🔌 Configuration & Integrations

### ASP.NET Core Minimal APIs & Endpoint Metadata

Attach resilience requirements directly to ASP.NET Core Minimal API endpoints:

```csharp
using EricksonLopez.Resilience.AspNetCore.Extensions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

app.MapGet("/api/products/{id}", async (string id, IProductCatalog catalog) =>
{
    var product = await catalog.GetByIdAsync(id);
    return product is not null ? Results.Ok(product) : Results.NotFound();
})
.RequireResilience("product-catalog-policy");
```

### HttpClient Delegating Handlers

Attach full-fledged resilience pipelines to `IHttpClientFactory` typed clients using out-of-the-box standard presets or custom policies:

```csharp
using EricksonLopez.Resilience.AspNetCore.Extensions;
using Microsoft.Extensions.DependencyInjection;

// Standard preset: Timeout (30s) + Exponential Jitter Retry (3 attempts) + Circuit Breaker
services.AddHttpClient("ExternalService")
    .AddStandardResilienceHandler();

// Custom named policy binding
services.AddHttpClient("LegacyPaymentGateway")
    .AddResiliencePolicy("payment-gateway-policy");
```

### OpenTelemetry Metrics & Distributed Tracing

Enable standardized OpenTelemetry instrumentation with zero reflection:

```csharp
using System;
using EricksonLopez.Resilience.OpenTelemetry.Extensions;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

// 1. Register OpenTelemetry Meter and ActivitySource:
services.AddOpenTelemetry()
    .WithMetrics(metrics =>
    {
        metrics.AddMeter("EricksonLopez.Resilience");
    })
    .WithTracing(tracing =>
    {
        tracing.AddSource("EricksonLopez.Resilience");
    });

// 2. Optionally attach per-strategy telemetry hooks via WithTelemetry() extensions:
using EricksonLopez.Resilience.Options;

var retryOpts = new RetryStrategyOptions { MaxRetryAttempts = 3 }.WithTelemetry();
var cbOpts = new CircuitBreakerStrategyOptions { MinimumThroughput = 5 }.WithTelemetry();
var timeoutOpts = new TimeoutStrategyOptions { Timeout = TimeSpan.FromSeconds(10) }.WithTelemetry();

// High-level execution telemetry (duration, correlation, tenant) is emitted automatically
// by PollyResilienceExecutor without any strategy-level opt-in.
```

#### Emitted Metrics & Activity Tags

| Metric / Tag Name | Type | Description |
|---|---|---|
| `resilience.execution.duration` | Histogram (ms) | Total execution duration per pipeline execution |
| `resilience.retry.attempts` | Counter | Total retry attempts executed |
| `resilience.circuit_breaker.state_changes` | Counter | Circuit breaker transitions (`Closed`, `Open`, `HalfOpen`) |
| `resilience.timeout.rejections` | Counter | Total operations aborted due to timeout expiration |
| `resilience.rate_limiter.rejections` | Counter | Total requests rejected by rate limiting policies |
| `resilience.circuit_breaker.rejections` | Counter | Total requests fast-rejected by an open or isolated circuit breaker |
| Span Tag: `resilience.policy` | String | Logical name of the resilience policy |
| Span Tag: `resilience.operation` | String | Contextual operation name |
| Span Tag: `resilience.tenant_id` | String | Multi-tenant identifier |
| Span Tag: `resilience.correlation_id` | String | Distributed correlation identifier |

### Mediator Pipeline Behavior

Integrate resilience into `EricksonLopez.Mediator` with minimized-allocation struct continuations:

```csharp
using EricksonLopez.Resilience.DependencyInjection;
using EricksonLopez.Resilience.Extensions;
using EricksonLopez.Resilience.Mediator.Extensions;
using Microsoft.Extensions.DependencyInjection;

// 1. Register EricksonLopez.Mediator and handlers per the EricksonLopez.Mediator documentation:
//    see https://github.com/ericksonlopezf/dotnet-mediator

// 2. Register the resilience struct pipeline behavior:
services.AddResiliencePipelineBehavior();

// 3. Ensure the resilience infrastructure is registered:
services.AddEricksonLopezResilience(opt =>
{
    opt.AddPolicy("my-policy", builder => builder.AddStandardResilience());
});
```

### Reflection-Free Configuration Binders

Bind strategy options directly from `IConfigurationSection` using AOT-safe explicit parsers. Scalar values (`int`, `double`, `TimeSpan`) use reflection-free parsing; enum-typed options (`BackoffType`, `RateLimiterType`) use `Enum.TryParse<T>` with compile-time-known types, which is AOT-compatible in .NET 10 via generic specialization:

```csharp
using EricksonLopez.Resilience.DependencyInjection;
using EricksonLopez.Resilience.Options;
using Microsoft.Extensions.Configuration;

// Bind strongly-typed strategy options without reflection:
RetryStrategyOptions retryOptions = configuration.GetSection("Retry").BindRetryOptions();
TimeoutStrategyOptions timeoutOptions = configuration.GetSection("Timeout").BindTimeoutOptions();
CircuitBreakerStrategyOptions circuitOptions = configuration.GetSection("CircuitBreaker").BindCircuitBreakerOptions();
RateLimiterStrategyOptions rateLimiterOptions = configuration.GetSection("RateLimiter").BindRateLimiterOptions();
```

---

## 🧪 Testing & Quality

### Zero-Overhead Unit Testing with PassthroughResiliencePipeline

In unit test suites, bypass resilience strategy evaluation completely using `PassthroughResiliencePipeline.Instance`:

```csharp
using System.Threading.Tasks;
using EricksonLopez.Resilience;
using EricksonLopez.Resilience.Pipelines;
using EricksonLopez.Result;
using Xunit;
using AwesomeAssertions;

public sealed class OrderServiceTests
{
    [Fact]
    public async Task ProcessOrder_ShouldSucceed_WhenPassthroughPipelineIsUsed()
    {
        // Arrange
        IResiliencePipeline pipeline = PassthroughResiliencePipeline.Instance;

        // Act
        var result = await pipeline.ExecuteAsync(async ct =>
        {
            await Task.Yield();
            return Result<int>.Success(100);
        });

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(100);
    }
}
```

### Mocking & Execution Verification

Verify execution calls and contextual arguments using standard mocking frameworks:

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Resilience;
using EricksonLopez.Result;
using NSubstitute;
using Xunit;

public sealed class PaymentServiceMockTests
{
    [Fact]
    public async Task ProcessPayment_DispatchesToExpectedPolicy()
    {
        // Arrange
        var executor = Substitute.For<IResilienceExecutor>();
        var service = new PaymentService(executor);

        executor.ExecuteAsync(
            "payment-policy",
            Arg.Any<Func<CancellationToken, ValueTask<Result<string>>>>(),
            Arg.Any<CancellationToken>())
            .Returns(ValueTask.FromResult(Result<string>.Success("REC-12345")));

        // Act
        var result = await service.ExecutePaymentAsync(CancellationToken.None);

        // Assert
        await executor.Received(1).ExecuteAsync(
            "payment-policy",
            Arg.Any<Func<CancellationToken, ValueTask<Result<string>>>>(),
            Arg.Any<CancellationToken>());
    }
}
```

### Quality Gates & Mutation Testing

The repository enforces industry-leading software engineering quality standards:

1. **Zero Warnings Policy**: Compiled with `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>` and `<WarningLevel>5</WarningLevel>` on `.NET 10 LTS` (`net10.0`).
2. **Mutation Testing Quality Gate (Stryker.NET)**:
   - **Fast CI**: Pushes and Pull Requests execute fast unit tests, Cobertura coverage, and Native AOT smoke testing.
   - **Quality Gate Execution**: Matrix Stryker mutation testing (`thresholds: { break: 95, high: 100, low: 98 }`) is executed across all 7 packages on scheduled weekly runs, release verification, and manual dispatch (`mutation-testing/stryker`).
   - **Release Gate Validation**: Before publishing to NuGet, the release workflow validates that the target commit achieved a mutation score ≥ 95%.
3. **Architectural Compliance**: Enforced via deterministic BCL `System.Reflection` architecture tests and `scripts/verify-compliance.ps1` (0 violations).
4. **Native AOT & Trimming Smoke Testing**: 35 automated assertions across all 7 packages verified under full `ILLink` trimming and `PublishAot=true` Linux-x64 binaries in CI.

---

## ⚡ Performance Benchmarks

> **Environment:** `.NET 10.0` (`BenchmarkDotNet`, `ShortRun + MemoryDiagnoser`, baseline tracked in `benchmarks/results/baseline.json`).
>
> **Allocation Model (`ADR-020`):** Engine-level `Polly.ResilienceContext` instances are pooled via `ResilienceContextPool.Shared` (**0 B** steady-state allocation on `DirectPollyExecution` / `PassthroughResiliencePipeline`), while strategy wrapper paths measure **24 B** (`Retry` / `CircuitBreaker`), **40 B** (`RateLimiter`), and **264 B** (`Timeout`, due to linked `CancellationTokenSource` + cloned context isolation).

### Primary Operations Benchmark

| Method | Mean (`baseline.json`) | Allocated | Actual Configured Pipeline |
|---|---:|---:|---|
| `DirectPollyExecution` | **114.25 ns** | **0 B** | Raw Polly v8.9.1 `ResiliencePipeline.Empty` baseline |
| `PermittedExecution` *(RateLimiter)* | **122.34 ns** | **40 B** | Sliding-window rate limiter permit path |
| `EcosystemPipelineExecution` | **143.75 ns** | **264 B** | 30s Timeout pipeline (`CancellationTokenSource` allocation) |
| `SuccessfulPathWithRetryPolicy` | **151.41 ns** | **24 B** | Retry healthy fast-path (`ExecutionState` / Polly) |
| `ClosedCircuitHealthyExecution` | **160.87 ns** | **24 B** | Closed circuit breaker fast-path |
| `ResultResilientExecution` | **184.67 ns** | **264 B** | Typed `Result<int>` 30s Timeout pipeline |
| `EcosystemExecutorExecution` | **233.20 ns** | **264 B** | Registry lookup + Timeout execution + 0-listener OTel fast-path |

> **Scope Boundary (At-Least-Once Execution):** Retries and speculative hedging are **at-least-once** execution mechanisms—not idempotency guarantees. For mutating operations, always propagate an immutable `CorrelationId`/`IdempotencyKey` via `ResilienceContext` paired with `EricksonLopez.Idempotency` and open a fresh Unit of Work per attempt (see [`docs/architecture.md`](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/architecture.md)).

---

## 🌐 Compatibility & Technical Matrix

### Target Frameworks & Native AOT Support

| Package | .NET 10.0 LTS (`net10.0`) | Native AOT | Trimmable | Notes |
|---|:---:|:---:|:---:|---|
| `EricksonLopez.Resilience.Abstractions` | ✅ | ✅ | ✅ | Pure L0 contracts, zero external dependencies |
| `EricksonLopez.Resilience` | ✅ | ✅ | ✅ | Core strategy builders & registries |
| `EricksonLopez.Resilience.Polly` | ✅ | ✅ | ✅ | L4 Polly v8+ infrastructure engine adapter |
| `EricksonLopez.Resilience.DependencyInjection` | ✅ | ✅ | ✅ | Reflection-free service collection binders |
| `EricksonLopez.Resilience.Mediator` | ✅ | ✅ | ✅ | Struct-continuation pipeline behavior |
| `EricksonLopez.Resilience.OpenTelemetry` | ✅ | ✅ | ✅ | W3C semantic metrics & distributed tracing |
| `EricksonLopez.Resilience.AspNetCore` | ✅ | ✅ | ✅ | Minimal API metadata & HttpClient handlers |

### Resilience Strategy Execution Ordering

To prevent resource exhaustion and cascading failures, strategies are executed in a deterministic order:

| Order | Strategy | Position | Responsibility |
|:---:|---|:---:|---|
| **1** | **Rate Limiter** | Outer | Sheds load immediately if system or concurrency limits are exceeded |
| **2** | **Total Timeout** | Boundary | Enforces overall SLA deadline across all retry attempts |
| **3** | **Retry with Jitter** | Mid-Layer | Recovers from transient glitches using exponential decorrelated backoff and short-circuits immediately on `CircuitBrokenException` |
| **4** | **Circuit Breaker** | Inner Guard | Observes individual attempt outcomes and fails fast if downstream dependency is unhealthy |
| **5** | **Hedging / Attempt Timeout** | Innermost | Dispatches speculative parallel executions or bounds single-attempt latency |
| **6** | **Target Operation** | Core | Protected domain service, database command, or remote HTTP call |

---

> **Target Framework & Lifecycle Policy**: Pure `.NET 10` (`net10.0` Modern LTS) runtime floor with zero legacy polyfills and 100% Native AOT & trimming compliance — alongside `.NET Standard 2.0` (`netstandard2.0`) exclusively for Roslyn analyzers and incremental source generators.

## 🏛️ Architecture & Design Principles

### Clean Architecture Layer Segregation

```mermaid
flowchart TD
    subgraph Presentation ["Presentation Layer (L3)"]
        API["ASP.NET Core Minimal APIs / Endpoints"]
        DelegatingHandler["ResilienceDelegatingHandler"]
    end

    subgraph Application ["Application Layer (L2 / L3)"]
        Mediator["EricksonLopez.Mediator"]
        PipelineBehavior["ResiliencePipelineBehavior"]
        Services["Application Services"]
        Abstractions["IResilienceExecutor / IResiliencePipeline"]
    end

    subgraph Core ["EricksonLopez.Resilience (Domain/Application Boundary - L2)"]
        Builder["ResiliencePipelineBuilder"]
        Classifier["ResultRetryClassifier"]
        Registry["ResiliencePipelineRegistry"]
    end

    subgraph Infrastructure ["Infrastructure Layer (EricksonLopez.Resilience.Polly - L4)"]
        PollyAdapter["PollyResiliencePipeline"]
        PollyTranslator["PollyPipelineBuilderTranslator"]
        PollyEngine["Polly v8.9.1 Core Engine"]
    end

    API --> DelegatingHandler
    API --> Mediator
    Mediator --> PipelineBehavior
    PipelineBehavior --> Abstractions
    Services --> Abstractions
    DelegatingHandler --> Abstractions
    Abstractions --> Core
    Core --> Infrastructure
    Infrastructure --> PollyEngine
```

### Resilience Strategy Execution Sequence

```mermaid
sequenceDiagram
    autonumber
    actor Client
    participant RateLimiter as "Rate Limiter (Shed Overload)"
    participant Timeout as "Total Timeout (SLA Bound)"
    participant Retry as "Retry with Jitter (Transient Recovery)"
    participant CircuitBreaker as "Circuit Breaker (Fail-Fast)"
    participant Target as "Target Operation / Resource"

    Client->>RateLimiter: "ExecuteAsync()"
    RateLimiter->>Timeout: "Allowed Throughput"
    Timeout->>Retry: "Budget Clock Active"
    Retry->>CircuitBreaker: "Attempt 1"
    CircuitBreaker->>Target: "Circuit Closed"
    Target-->>CircuitBreaker: "Transient Failure (503 / Result.Failure)"
    CircuitBreaker-->>Retry: "Record Failure & Propagate"
    Retry->>CircuitBreaker: "Attempt 2 (Decorrelated Jitter Backoff)"
    CircuitBreaker->>Target: "Circuit Closed"
    Target-->>CircuitBreaker: "Success (200 OK / Result.Success)"
    CircuitBreaker-->>Retry: "Record Success"
    Retry-->>Timeout: "Pass Outcome"
    Timeout-->>RateLimiter: "Within SLA Budget"
    RateLimiter-->>Client: "Result<T>"
```

### Circuit Breaker State Machine

```mermaid
stateDiagram-v2
    [*] --> Closed

    Closed --> Open : "Failure Ratio >= Threshold && Throughput >= Min"
    note right of Closed : "Normal operation. Executions proceed directly."

    Open --> HalfOpen : "BreakDuration Elapsed"
    note right of Open : "Fail-fast active. Throws CircuitBrokenException immediately."

    HalfOpen --> Closed : "Trial Executions Succeed"
    HalfOpen --> Open : "Trial Execution Fails"
    note right of HalfOpen : "Probing downstream health with trial requests."
```

---

## 🛡️ Best Practices & Anti-Patterns

| Scenario | ❌ Avoid | ✅ Recommended |
|---|---|---|
| **Architecture Coupling** | Referencing Polly types in domain/application layers | Injecting first-party `IResilienceExecutor` abstractions |
| **Result Pattern** | Treating returned `Result.Failure` as an unhandled exception | Using `AddResultRetry()` with automatic `ResultRetryClassifier` |
| **Database Transactions** | Wrapping `ExecuteAsync` inside an active `using var tx` block | Opening fresh transactions / Unit of Work *inside* the execution delegate |
| **Concurrency Conflicts** | Retrying with stale in-memory entity state | Reloading fresh aggregate state inside the retry delegate |
| **Asynchronous Flow** | Blocking synchronously with `.Result` or `.GetAwaiter().GetResult()` | Awaiting pure `ValueTask` APIs (`await executor.ExecuteAsync(...)`) |
| **Idempotency** | Generating a new idempotency key inside the retry loop | Generating the idempotency key outside and propagating it via `ResilienceContext` |
| **Circuit Breaker** | Setting `MinimumThroughput` too low (e.g., 1 or 2) | Setting realistic throughput (e.g. 10+) to avoid false-positive breaks |
| **Context Overhead** | Sharing or reusing `ResilienceContext` instances across concurrent calls (risks state/tenant leakage) | Using `ResilienceContext.Create(...)` for a fresh, isolated context per execution — low-allocation by design (~32–112 bytes); Polly's internal pool manages engine-level state automatically |

---

## ⚠️ Troubleshooting & Common Pitfalls

> [!CAUTION]
> Always ensure database transactions and EF Core `DbContext` state are initialized *inside* the retry delegate. Retrying an operation on a dirty `DbContext` instance will cause entity tracking corruptions and unexpected `DbUpdateConcurrencyException` failures.

### 1. `ResiliencePolicyNotFoundException` on Startup
- **Symptom**: Calling `executor.ExecuteAsync("my-policy", ...)` throws `ResiliencePolicyNotFoundException`.
- **Low-Level Cause**: The policy name string was not registered in `IServiceCollection` or contains a typographical mismatch.
- **Resolution**: Verify that `services.AddResiliencePolicy("my-policy", ...)` or `services.AddResiliencePolicy<T>()` was registered before building the service provider.

### 2. Domain Validation Failures Triggering Retries
- **Symptom**: Invalid inputs (e.g. empty customer name) trigger 3 retry attempts before returning 400 Bad Request.
- **Low-Level Cause**: Using standard exception retries or custom predicates that treat all failures as transient.
- **Resolution**: Use `AddResultRetry()`. The built-in `ResultRetryClassifier` inspects `Error.Type` and `Error.Retryability`, automatically skipping permanent errors (`Validation`, `Conflict`, `Unauthorized`).

### 3. Circuit Breaker Opening Under Low Traffic
- **Symptom**: A single failed request causes the circuit breaker to trip open.
- **Low-Level Cause**: `MinimumThroughput` was left at default or set too low (e.g., 2), making a single failure exceed the `FailureRatio` (0.5).
- **Resolution**: Set `MinimumThroughput` to a minimum of 10 or 20 and configure `SamplingDuration` to at least 20–30 seconds.

### 4. `RateLimitRejectedException` Thrown Immediately
- **Symptom**: Requests are rejected during minor traffic bursts.
- **Low-Level Cause**: `QueueLimit` is set to `0` on the rate limiter options, disabling request queueing.
- **Resolution**: If smoothing traffic bursts is desired, increase `QueueLimit` (e.g., `QueueLimit = 50`) on `RateLimiterStrategyOptions`.

---

## 🌐 Part of the EricksonLopez Ecosystem

`EricksonLopez.Resilience` is part of the standardized, high-performance **EricksonLopez** enterprise .NET ecosystem:

- 🧱 [**EricksonLopez.SharedKernel**](https://github.com/ericksonlopezf/dotnet-shared-kernel) — Domain Primitives, Specifications, and Enterprise Domain Events.
- ⚡ [**EricksonLopez.Result**](https://github.com/ericksonlopezf/dotnet-result) — High-Performance Struct-Based Result Pattern and Railway-Oriented Programming.
- 🛡️ **EricksonLopez.Resilience** — Fault Tolerance, Polly v8 Isolation, Result Error Classification, and Hedging Pipelines.
- 🔄 [**EricksonLopez.Concurrency**](https://github.com/ericksonlopezf/dotnet-concurrency) — Optimistic Concurrency Control, Lock Management, and Conflict Resolution.
- 🔑 [**EricksonLopez.Idempotency**](https://github.com/ericksonlopezf/dotnet-idempotency) — Transactional Idempotency Engines and Distributed Request Deduplication.
- 📬 [**EricksonLopez.Mediator**](https://github.com/ericksonlopezf/dotnet-mediator) — Zero-Allocation In-Memory Command/Query Dispatcher and Pipeline Behaviors.
- 🏢 [**EricksonLopez.MultiTenancy**](https://github.com/ericksonlopezf/dotnet-multitenancy) — Multi-Tenant Isolation, Tenant Resolution, and Context Lifecycle.
- 🔍 [**EricksonLopez.Specification**](https://github.com/ericksonlopezf/dotnet-specification) — Composable, AOT-First Specification Pattern and Query Builders.
- 💳 [**EricksonLopez.Transaction**](https://github.com/ericksonlopezf/dotnet-transaction) — Database Transaction Management, Unit of Work, and Outbox Coordination.

Explore the complete ecosystem at [https://ericksonlopez.dev](https://ericksonlopez.dev).

---

## 🤝 Contributing

We welcome contributions! Please review our development guidelines and quality standards:

### Local Development Setup

```bash
# 1. Clone repository
git clone https://github.com/ericksonlopezf/dotnet-resilience.git
cd dotnet-resilience

# 2. Build solution (.NET 10 LTS)
dotnet build EricksonLopez.Resilience.slnx --configuration Release

# 3. Run test suite with code coverage
dotnet test EricksonLopez.Resilience.slnx --configuration Release

# 4. Verify Native AOT smoke testing
dotnet publish tests/EricksonLopez.Resilience.AotSmokeTest/EricksonLopez.Resilience.AotSmokeTest.csproj -c Release -r linux-x64 --self-contained -o ./aot-output

# 5. Execute architectural compliance auditor
pwsh -File scripts/verify-compliance.ps1

# 6. Run benchmarks
dotnet run -c Release --project benchmarks/EricksonLopez.Resilience.Benchmarks/EricksonLopez.Resilience.Benchmarks.csproj

# 7. Run mutation testing (Stryker.NET)
dotnet stryker --config-file stryker-abstractions-config.json
dotnet stryker --config-file stryker-core-config.json
dotnet stryker --config-file stryker-polly-config.json
dotnet stryker --config-file stryker-dependencyinjection-config.json
dotnet stryker --config-file stryker-mediator-config.json
dotnet stryker --config-file stryker-opentelemetry-config.json
dotnet stryker --config-file stryker-aspnetcore-config.json
```

Please read our [Contributing Guidelines](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/CONTRIBUTING.md), [Code of Conduct](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/CODE_OF_CONDUCT.md), [Security Policy](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/SECURITY.md), [Support Policy](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/SUPPORT.md), and [Architecture Decision Records](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/docs/decisions/readme.md) before submitting pull requests.

---

## 📄 License

Distributed under the [MIT License](https://github.com/ericksonlopezf/dotnet-resilience/blob/main/LICENSE). Copyright © 2026 Erickson Lopez.
