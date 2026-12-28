# Packages Reference

## 1. Published Packages

All 7 packages in the `EricksonLopez.Resilience` ecosystem target pure `.NET 10 LTS` (`net10.0`) and are published to [NuGet.org](https://www.nuget.org/).

| Package | NuGet Layer | NuGet |
|---|---|:---:|
| [`EricksonLopez.Resilience.Abstractions`](../src/EricksonLopez.Resilience.Abstractions) | L0 Foundation | [![NuGet](https://img.shields.io/nuget/v/EricksonLopez.Resilience.Abstractions.svg)](https://www.nuget.org/packages/EricksonLopez.Resilience.Abstractions) |
| [`EricksonLopez.Resilience`](../src/EricksonLopez.Resilience) | L2 Core | [![NuGet](https://img.shields.io/nuget/v/EricksonLopez.Resilience.svg)](https://www.nuget.org/packages/EricksonLopez.Resilience) |
| [`EricksonLopez.Resilience.Polly`](../src/EricksonLopez.Resilience.Polly) | L4 Infrastructure | [![NuGet](https://img.shields.io/nuget/v/EricksonLopez.Resilience.Polly.svg)](https://www.nuget.org/packages/EricksonLopez.Resilience.Polly) |
| [`EricksonLopez.Resilience.DependencyInjection`](../src/EricksonLopez.Resilience.DependencyInjection) | L3 Integration | [![NuGet](https://img.shields.io/nuget/v/EricksonLopez.Resilience.DependencyInjection.svg)](https://www.nuget.org/packages/EricksonLopez.Resilience.DependencyInjection) |
| [`EricksonLopez.Resilience.Mediator`](../src/EricksonLopez.Resilience.Mediator) | L3 Integration | [![NuGet](https://img.shields.io/nuget/v/EricksonLopez.Resilience.Mediator.svg)](https://www.nuget.org/packages/EricksonLopez.Resilience.Mediator) |
| [`EricksonLopez.Resilience.OpenTelemetry`](../src/EricksonLopez.Resilience.OpenTelemetry) | L3 Observability | [![NuGet](https://img.shields.io/nuget/v/EricksonLopez.Resilience.OpenTelemetry.svg)](https://www.nuget.org/packages/EricksonLopez.Resilience.OpenTelemetry) |
| [`EricksonLopez.Resilience.AspNetCore`](../src/EricksonLopez.Resilience.AspNetCore) | L3 Presentation | [![NuGet](https://img.shields.io/nuget/v/EricksonLopez.Resilience.AspNetCore.svg)](https://www.nuget.org/packages/EricksonLopez.Resilience.AspNetCore) |

---

## 2. Framework Compatibility Matrix

All packages target pure `.NET 10.0 LTS` (`net10.0`) with zero legacy polyfills and 100% Native AOT & trimming compliance.

| Package | .NET 10.0 LTS (`net10.0`) | Native AOT | Trimming-Safe |
|---|:---:|:---:|:---:|
| `EricksonLopez.Resilience.Abstractions` | ✅ | ✅ | ✅ |
| `EricksonLopez.Resilience` | ✅ | ✅ | ✅ |
| `EricksonLopez.Resilience.Polly` | ✅ | ✅ | ✅ |
| `EricksonLopez.Resilience.DependencyInjection` | ✅ | ✅ | ✅ |
| `EricksonLopez.Resilience.Mediator` | ✅ | ✅ | ✅ |
| `EricksonLopez.Resilience.OpenTelemetry` | ✅ | ✅ | ✅ |
| `EricksonLopez.Resilience.AspNetCore` | ✅ | ✅ | ✅ |

---

## 3. Central Package Management — Pinned Dependency Versions

All production and test dependency versions are centrally managed in [`Directory.Packages.props`](../Directory.Packages.props) (`ManagePackageVersionsCentrally=true`).

### Production Dependencies

| Package | Pinned Version | Used By |
|---|---|---|
| `EricksonLopez.Result` | `4.0.0` | `EricksonLopez.Resilience` (Core) |
| `EricksonLopez.Mediator` | `3.0.0` | `EricksonLopez.Resilience.Mediator` |
| `Polly.Core` | `8.8.0` | `EricksonLopez.Resilience.Polly` (L4 only) |
| `Polly.RateLimiting` | `8.8.0` | `EricksonLopez.Resilience.Polly` (L4 only) |
| `System.Threading.RateLimiting` | `10.0.12` | `EricksonLopez.Resilience.Abstractions`, `EricksonLopez.Resilience.Polly` |
| `Microsoft.Extensions.DependencyInjection.Abstractions` | `10.0.16` | `DependencyInjection`, `Mediator` |
| `Microsoft.Extensions.Configuration.Abstractions` | `10.0.12` | `DependencyInjection` |
| `Microsoft.Extensions.Options` | `10.0.12` | `DependencyInjection` |
| `Microsoft.Extensions.Logging.Abstractions` | `10.0.12` | `DependencyInjection`, `Polly` |
| `Microsoft.AspNetCore.App` *(FrameworkReference)* | `.NET 10 SDK` | `EricksonLopez.Resilience.AspNetCore` *(provides Minimal API, HealthChecks, and `Microsoft.Extensions.Http` contracts)* |
| `OpenTelemetry.Api` | `1.19.1` | `OpenTelemetry` |
| `Microsoft.SourceLink.GitHub` | `10.0.401` | All production packages |

> **CPM Entries for Tests & Benchmarks**: `Directory.Packages.props` also pins `Microsoft.Extensions.DependencyInjection` (`10.0.16`), `Microsoft.Extensions.Configuration` (`10.0.12`), `Microsoft.Extensions.Logging` (`10.0.11`), `Microsoft.Extensions.Http` (`10.0.12`), and `Microsoft.AspNetCore.Http.Abstractions` (`2.3.13`) for test/benchmark projects and legacy compatibility pinning without direct `src/` package references.

### Test & Benchmark Dependencies

| Package | Pinned Version | Used By |
|---|---|---|
| `Microsoft.NET.Test.Sdk` | `18.10.1` | All test projects |
| `xunit` | `2.9.3` | All test projects |
| `xunit.runner.visualstudio` | `4.0.0` | All test projects |
| `AwesomeAssertions` | `9.6.0` | All test projects |
| `NSubstitute` | `6.2.0` | Unit test projects |
| `coverlet.collector` | `10.0.1` | All test projects (coverage) |
| `BenchmarkDotNet` | `0.15.8` | Benchmarks project |
| `FsCheck.Xunit` | `3.0.0` | Property-based testing |

---

## 4. Installation Guide

### Minimal Installation (Framework with DI)

```bash
dotnet add package EricksonLopez.Resilience.DependencyInjection
```

This transitively includes `EricksonLopez.Resilience.Abstractions`, `EricksonLopez.Resilience`, and `EricksonLopez.Resilience.Polly`.

### Optional Extensions

```bash
# OpenTelemetry metrics and distributed tracing
dotnet add package EricksonLopez.Resilience.OpenTelemetry

# ASP.NET Core endpoint metadata and resilient HttpClient
dotnet add package EricksonLopez.Resilience.AspNetCore

# EricksonLopez.Mediator pipeline behavior integration
dotnet add package EricksonLopez.Resilience.Mediator
```

---

## 5. Benchmarks

Performance benchmarks are located in [`benchmarks/EricksonLopez.Resilience.Benchmarks/`](../benchmarks/EricksonLopez.Resilience.Benchmarks/) using [BenchmarkDotNet](https://benchmarkdotnet.org/) v0.15.8.

To run the full benchmark suite:

```bash
dotnet run -c Release --project benchmarks/EricksonLopez.Resilience.Benchmarks/EricksonLopez.Resilience.Benchmarks.csproj
```

Baseline results are stored in `benchmarks/results/` and automatically updated by the weekly benchmarks workflow (`weekly-benchmarks.yml`). The benchmark regression gate (`benchmark-regression-gate.yml`) compares PR changes against the stored baseline and fails if latency regression exceeds 5%.


---

## 6. Samples

The repository includes an official executable reference application at [`samples/Showcase/`](../samples/Showcase/):

```bash
# Run all progressive learning levels (0-10) and cookbook recipes
dotnet run --project samples/Showcase/EricksonLopez.Resilience.Showcase.csproj -- all

# Run a specific level (e.g., level 3)
dotnet run --project samples/Showcase/EricksonLopez.Resilience.Showcase.csproj -- 3

# Run only the cookbook production recipes
dotnet run --project samples/Showcase/EricksonLopez.Resilience.Showcase.csproj -- cookbook
```

See [`docs/showcase/`](showcase/) for the step-by-step documentation for each level.
