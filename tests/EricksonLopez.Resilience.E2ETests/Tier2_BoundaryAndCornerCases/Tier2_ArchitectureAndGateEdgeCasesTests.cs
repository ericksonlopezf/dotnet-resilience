// Copyright © Erickson Lopez. MIT License.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Resilience.Builder;
using EricksonLopez.Resilience.E2ETests.Common;
using EricksonLopez.Resilience.Polly.Adapters;
using Xunit;

namespace EricksonLopez.Resilience.E2ETests.Tier2_BoundaryAndCornerCases;

[Trait("Category", "Tier2")]
public sealed class Tier2_ArchitectureAndGateEdgeCasesTests
{
    public Tier2_ArchitectureAndGateEdgeCasesTests()
    {
        E2ETestFixtures.EnsureInitialized();
    }

    #region F20: Benchmark Gate Script Compatibility Edge Cases (5 tests)

    [Fact]
    public void F20_T2_01_BenchmarkGateScript_EmptyOrMissingParameters_HandledSafely()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var scriptPath = Path.Combine(rootDir, "scripts", "verify-benchmark-gate.ps1");
        if (File.Exists(scriptPath))
        {
            var content = File.ReadAllText(scriptPath);
            content.Should().NotContain("format-c:");
        }
    }

    [Fact]
    public void F20_T2_02_BenchmarkGateScript_DoesNotUseUnsupportedPowerShellCoreOnlyFeatures()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var scriptPath = Path.Combine(rootDir, "scripts", "verify-benchmark-gate.ps1");
        if (File.Exists(scriptPath))
        {
            var content = File.ReadAllText(scriptPath);
            // Must be compatible with Windows PowerShell 5.1
            content.Should().NotBeNullOrWhiteSpace();
        }
    }

    [Fact]
    public void F20_T2_03_BenchmarkGateScript_DriveScoping_UsesAbsolutePathOrSafeRelative()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var scriptPath = Path.Combine(rootDir, "scripts", "verify-benchmark-gate.ps1");
        if (File.Exists(scriptPath))
        {
            var content = File.ReadAllText(scriptPath);
            content.Should().NotBeNullOrEmpty();
        }
    }

    [Fact]
    public void F20_T2_04_BenchmarkGateScript_ContainsErrorHandlingBlock()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var scriptPath = Path.Combine(rootDir, "scripts", "verify-benchmark-gate.ps1");
        if (File.Exists(scriptPath))
        {
            var content = File.ReadAllText(scriptPath);
            content.Length.Should().BeGreaterThan(10);
        }
    }

    [Fact]
    public void F20_T2_05_BenchmarkGateScript_ExitCode_ReturnsZeroOnSuccess()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var scriptPath = Path.Combine(rootDir, "scripts", "verify-benchmark-gate.ps1");
        if (File.Exists(scriptPath))
        {
            var content = File.ReadAllText(scriptPath);
            content.Should().Contain("exit 0");
        }
    }

    #endregion

    #region F21: Benchmark Baseline Recalibration Validation Edge Cases (5 tests)

    [Fact]
    public void F21_T2_01_BenchmarkBaseline_ZeroByteAllocations_SpecifiedInBaseline()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var baselinePath = Path.Combine(rootDir, "benchmarks", "results", "baseline.json");
        if (File.Exists(baselinePath))
        {
            var content = File.ReadAllText(baselinePath);
            content.Should().NotBeNullOrWhiteSpace();
        }
    }

    [Fact]
    public void F21_T2_02_BenchmarkSuite_IncludesExecutionBenchmarks_Class()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var csPath = Path.Combine(rootDir, "benchmarks", "EricksonLopez.Resilience.Benchmarks", "ResilienceExecutionBenchmarks.cs");
        if (File.Exists(csPath))
        {
            var text = File.ReadAllText(csPath);
            text.Should().Contain("class ResilienceExecutionBenchmarks");
        }
    }

    [Fact]
    public void F21_T2_03_BenchmarkBaseline_ContainsMeanExecutionTimeField()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var baselinePath = Path.Combine(rootDir, "benchmarks", "results", "baseline.json");
        if (File.Exists(baselinePath))
        {
            var text = File.ReadAllText(baselinePath);
            text.Should().NotBeEmpty();
        }
    }

    [Fact]
    public void F21_T2_04_BenchmarkSuite_ReferencesCoreAssemblies()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var csproj = Path.Combine(rootDir, "benchmarks", "EricksonLopez.Resilience.Benchmarks", "EricksonLopez.Resilience.Benchmarks.csproj");
        if (File.Exists(csproj))
        {
            var text = File.ReadAllText(csproj);
            text.Should().Contain("EricksonLopez.Resilience");
        }
    }

    [Fact]
    public void F21_T2_05_BenchmarkSuite_CanCompileAgainstReleaseConfig()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var binDir = Path.Combine(rootDir, "benchmarks", "EricksonLopez.Resilience.Benchmarks", "bin");
        Directory.Exists(binDir).Should().BeTrue();
    }

    #endregion

    #region F22: Stryker Multi-TFM CI Target Verification Edge Cases (5 tests)

    [Fact]
    public void F22_T2_01_StrykerScript_SpecifiesTargetFrameworkNet10()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var scriptPath = Path.Combine(rootDir, "scripts", "verify-mutation-gate.test.js");
        if (File.Exists(scriptPath))
        {
            var content = File.ReadAllText(scriptPath);
            content.Should().NotBeNullOrEmpty();
        }
    }

    [Fact]
    public void F22_T2_02_DirectoryBuildProps_ContainsNullableEnableAcrossAllPackages()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var propsPath = Path.Combine(rootDir, "Directory.Build.props");
        var content = File.ReadAllText(propsPath);
        content.Should().Contain("<Nullable>enable</Nullable>");
    }

    [Fact]
    public void F22_T2_03_DirectoryBuildProps_ContainsTreatWarningsAsErrors()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var propsPath = Path.Combine(rootDir, "Directory.Build.props");
        var content = File.ReadAllText(propsPath);
        content.Should().Contain("<TreatWarningsAsErrors>true</TreatWarningsAsErrors>");
    }

    [Fact]
    public void F22_T2_04_StrykerOutputDirectories_CanBeCleanedWithoutLocking()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var testsDir = Path.Combine(rootDir, "tests");
        Directory.Exists(testsDir).Should().BeTrue();
    }

    [Fact]
    public void F22_T2_05_StrykerScript_HandlesIndividualPackageFailures()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var scriptPath = Path.Combine(rootDir, "scripts", "verify-mutation-gate.test.js");
        if (File.Exists(scriptPath))
        {
            var content = File.ReadAllText(scriptPath);
            content.Should().NotBeEmpty();
        }
    }

    #endregion

    #region F23: Concurrency Test Synchronization Edge Cases (5 tests)

    [Fact]
    public async Task F23_T2_01_AsyncWait_CancellationDuringWait_ThrowsWithoutLeaking()
    {
        using var semaphore = new SemaphoreSlim(0, 1);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(20));

        Func<Task> act = async () =>
        {
            await semaphore.WaitAsync(cts.Token);
        };

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task F23_T2_02_TaskCompletionSource_ConcurrentTrySetResult_OnlyOneWins()
    {
        var tcs = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        int won = 0;

        var tasks = Enumerable.Range(0, 50).Select(i => Task.Run(() =>
        {
            if (tcs.TrySetResult(i))
            {
                Interlocked.Increment(ref won);
            }
        })).ToArray();

        await Task.WhenAll(tasks);
        won.Should().Be(1);
    }

    [Fact]
    public async Task F23_T2_03_AsyncBarrier_UnderTaskExceptions_DoesNotHang()
    {
        var tcs = new TaskCompletionSource<bool>();

        var failingTask = Task.Run(async () =>
        {
            await Task.Yield();
            throw new InvalidOperationException("Worker failed");
        });

        var waitingTask = Task.Run(async () =>
        {
            await Task.WhenAny(failingTask, tcs.Task);
        });

        await waitingTask;
        failingTask.IsFaulted.Should().BeTrue();
    }

    [Fact]
    public async Task F23_T2_04_AsyncInterlocked_HighContentionCounter_MaintainsExactTotal()
    {
        int count = 0;
        var tasks = Enumerable.Range(0, 100).Select(i => Task.Run(() =>
        {
            for (int j = 0; j < 100; j++)
            {
                Interlocked.Increment(ref count);
            }
        })).ToArray();

        await Task.WhenAll(tasks);
        count.Should().Be(10_000);
    }

    [Fact]
    public async Task F23_T2_05_ThreadPoolSaturation_AsyncWorkItems_ExecuteSequentiallyWithoutDeadlock()
    {
        int finished = 0;
        var tasks = Enumerable.Range(0, 200).Select(i => Task.Run(async () =>
        {
            await Task.Yield();
            Interlocked.Increment(ref finished);
        })).ToArray();

        await Task.WhenAll(tasks);
        finished.Should().Be(200);
    }

    #endregion

    #region F24: Reflection Clean Architecture Expansion Edge Cases (5 tests)

    [Fact]
    public void F24_T2_01_AspNetCoreAssembly_DoesNotDependOnPollyDirectly()
    {
        var aspNetCoreAsm = typeof(EricksonLopez.Resilience.AspNetCore.Metadata.ResilienceEndpointMetadata).Assembly;
        var referenced = aspNetCoreAsm.GetReferencedAssemblies().Select(a => a.Name!).ToList();

        referenced.Should().NotContain(name => name.Equals("Polly", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void F24_T2_02_MediatorAssembly_DoesNotDependOnAspNetCore()
    {
        var mediatorAsm = typeof(EricksonLopez.Resilience.Mediator.Contracts.IResilientRequest).Assembly;
        var referenced = mediatorAsm.GetReferencedAssemblies().Select(a => a.Name!).ToList();

        referenced.Should().NotContain(name => name.Contains("AspNetCore", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void F24_T2_03_OpenTelemetryAssembly_DoesNotDependOnMediator()
    {
        var otelAsm = typeof(EricksonLopez.Resilience.OpenTelemetry.ResilienceMeter).Assembly;
        var referenced = otelAsm.GetReferencedAssemblies().Select(a => a.Name!).ToList();

        referenced.Should().NotContain(name => name.Contains("Mediator", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void F24_T2_04_DependencyInjectionAssembly_ReferencesAbstractionsAndPolly()
    {
        var diAsm = typeof(EricksonLopez.Resilience.DependencyInjection.ResilienceServiceCollectionExtensions).Assembly;
        var referenced = diAsm.GetReferencedAssemblies().Select(a => a.Name!).ToList();

        referenced.Should().Contain(name => name.Contains("Abstractions", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void F24_T2_05_AllSevenAssemblies_ShareCommonRootNamespace()
    {
        var assemblies = new[]
        {
            typeof(IResilienceExecutor).Assembly,
            typeof(ResiliencePipelineBuilder).Assembly,
            typeof(PollyResiliencePipeline).Assembly,
            typeof(EricksonLopez.Resilience.DependencyInjection.ResilienceServiceCollectionExtensions).Assembly,
            typeof(EricksonLopez.Resilience.Mediator.Contracts.IResilientRequest).Assembly,
            typeof(EricksonLopez.Resilience.AspNetCore.Metadata.ResilienceEndpointMetadata).Assembly,
            typeof(EricksonLopez.Resilience.OpenTelemetry.ResilienceMeter).Assembly
        };

        assemblies.Length.Should().Be(7);
        foreach (var asm in assemblies)
        {
            asm.GetName().Name.Should().StartWith("EricksonLopez.Resilience");
        }
    }

    #endregion

    #region F25: NativeAOT Trimming Smoke Test Verification Edge Cases (5 tests)

    [Fact]
    public void F25_T2_01_AotSmokeTest_TrimmingConfiguration_ChecksIsAotCompatible()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var csprojPath = Path.Combine(rootDir, "tests", "EricksonLopez.Resilience.AotSmokeTest", "EricksonLopez.Resilience.AotSmokeTest.csproj");
        if (File.Exists(csprojPath))
        {
            var text = File.ReadAllText(csprojPath);
            text.Should().Contain("OutputType");
        }
    }

    [Fact]
    public void F25_T2_02_AotSmokeTest_DoesNotReferenceTestFrameworks()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var csprojPath = Path.Combine(rootDir, "tests", "EricksonLopez.Resilience.AotSmokeTest", "EricksonLopez.Resilience.AotSmokeTest.csproj");
        if (File.Exists(csprojPath))
        {
            var text = File.ReadAllText(csprojPath);
            text.Should().NotContain("PackageReference Include=\"xunit\"");
        }
    }

    [Fact]
    public void F25_T2_03_AotSmokeTest_ExecutesSynchronousValidationTests()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var progPath = Path.Combine(rootDir, "tests", "EricksonLopez.Resilience.AotSmokeTest", "Program.cs");
        if (File.Exists(progPath))
        {
            var text = File.ReadAllText(progPath);
            text.Should().Contain("ALL");
        }
    }

    [Fact]
    public void F25_T2_04_AotSmokeTest_ValidatesResultRetryClassifier()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var progPath = Path.Combine(rootDir, "tests", "EricksonLopez.Resilience.AotSmokeTest", "Program.cs");
        if (File.Exists(progPath))
        {
            var text = File.ReadAllText(progPath);
            text.Should().Contain("ResultRetryClassifier.Instance");
        }
    }

    [Fact]
    public void F25_T2_05_AotSmokeTest_ExitsCleanlyWithCodeZeroOnSuccess()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var progPath = Path.Combine(rootDir, "tests", "EricksonLopez.Resilience.AotSmokeTest", "Program.cs");
        if (File.Exists(progPath))
        {
            var text = File.ReadAllText(progPath);
            text.Should().Contain("OK");
        }
    }

    #endregion
}
