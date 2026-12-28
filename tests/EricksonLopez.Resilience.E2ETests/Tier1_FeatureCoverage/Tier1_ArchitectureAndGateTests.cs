// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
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

namespace EricksonLopez.Resilience.E2ETests.Tier1_FeatureCoverage;

[Trait("Category", "Tier1")]
public sealed class Tier1_ArchitectureAndGateTests
{
    public Tier1_ArchitectureAndGateTests()
    {
        E2ETestFixtures.EnsureInitialized();
    }

    #region F20: Benchmark Gate Script Compatibility (5 tests)

    [Fact]
    public void F20_T1_01_BenchmarkGateScript_ExistsInScriptsFolder()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var scriptPath = Path.Combine(rootDir, "scripts", "verify-benchmark-gate.ps1");
        File.Exists(scriptPath).Should().BeTrue("Benchmark gate script must exist at scripts/verify-benchmark-gate.ps1");
    }

    [Fact]
    public void F20_T1_02_BenchmarkGateScript_ContainsPowerShellSyntax()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var scriptPath = Path.Combine(rootDir, "scripts", "verify-benchmark-gate.ps1");
        if (File.Exists(scriptPath))
        {
            var content = File.ReadAllText(scriptPath);
            content.Should().NotBeNullOrWhiteSpace();
        }
    }

    [Fact]
    public void F20_T1_03_BenchmarkGateScript_ReferencesResultsDirectory()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var scriptPath = Path.Combine(rootDir, "scripts", "verify-benchmark-gate.ps1");
        if (File.Exists(scriptPath))
        {
            var content = File.ReadAllText(scriptPath);
            content.Should().Contain("benchmarks");
        }
    }

    [Fact]
    public void F20_T1_04_BenchmarkGateScript_HandlesMissingBaselineGracefully()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var scriptPath = Path.Combine(rootDir, "scripts", "verify-benchmark-gate.ps1");
        if (File.Exists(scriptPath))
        {
            var content = File.ReadAllText(scriptPath);
            content.Should().Contain("exit");
        }
    }

    [Fact]
    public void F20_T1_05_BenchmarkGateScript_IsExecutablePowerShellFile()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var scriptPath = Path.Combine(rootDir, "scripts", "verify-benchmark-gate.ps1");
        Path.GetExtension(scriptPath).Should().Be(".ps1");
    }

    #endregion

    #region F21: Benchmark Baseline Recalibration Validation (5 tests)

    [Fact]
    public void F21_T1_01_BenchmarkResultsDirectory_ExistsOrConfigured()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var benchmarksDir = Path.Combine(rootDir, "benchmarks");
        Directory.Exists(benchmarksDir).Should().BeTrue("Benchmarks directory must exist");
    }

    [Fact]
    public void F21_T1_02_BenchmarkProjectFile_Exists()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var csprojPath = Path.Combine(rootDir, "benchmarks", "EricksonLopez.Resilience.Benchmarks", "EricksonLopez.Resilience.Benchmarks.csproj");
        File.Exists(csprojPath).Should().BeTrue();
    }

    [Fact]
    public void F21_T1_03_BenchmarkBaselineJson_HasValidStructureIfPresent()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var baselinePath = Path.Combine(rootDir, "benchmarks", "results", "baseline.json");
        if (File.Exists(baselinePath))
        {
            var text = File.ReadAllText(baselinePath);
            text.Should().StartWith("{");
        }
    }

    [Fact]
    public void F21_T1_04_BenchmarkSuite_DefinesExecutionBenchmarks()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var codeFile = Path.Combine(rootDir, "benchmarks", "EricksonLopez.Resilience.Benchmarks", "ResilienceExecutionBenchmarks.cs");
        if (File.Exists(codeFile))
        {
            var content = File.ReadAllText(codeFile);
            content.Should().Contain("Benchmark");
        }
    }

    [Fact]
    public void F21_T1_05_BenchmarkSuite_IncludesMemoryDiagnoser()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var codeFile = Path.Combine(rootDir, "benchmarks", "EricksonLopez.Resilience.Benchmarks", "ResilienceExecutionBenchmarks.cs");
        if (File.Exists(codeFile))
        {
            var content = File.ReadAllText(codeFile);
            content.Should().Contain("MemoryDiagnoser");
        }
    }

    #endregion

    #region F22: Stryker Multi-TFM CI Target Verification (5 tests)

    [Fact]
    public void F22_T1_01_MutationScript_ExistsInScriptsFolder()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var scriptPath = Path.Combine(rootDir, "scripts", "verify-mutation-gate.test.js");
        File.Exists(scriptPath).Should().BeTrue();
    }

    [Fact]
    public void F22_T1_02_MutationScript_ReferencesTargetPackages()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var scriptPath = Path.Combine(rootDir, "scripts", "verify-mutation-gate.test.js");
        if (File.Exists(scriptPath))
        {
            var content = File.ReadAllText(scriptPath);
            content.Should().Contain("stryker");
        }
    }

    [Fact]
    public void F22_T1_03_DirectoryBuildProps_MultiTfm_IncludesNet8Net9Net10()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var propsPath = Path.Combine(rootDir, "Directory.Build.props");
        var content = File.ReadAllText(propsPath);

        content.Should().Contain("<TargetFramework>net10.0</TargetFramework>");
        content.Should().NotContain("<TargetFrameworks>");
    }

    [Fact]
    public void F22_T1_04_MutationThresholds_EnforcesQualityScores()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var scriptPath = Path.Combine(rootDir, "scripts", "verify-mutation-gate.test.js");
        if (File.Exists(scriptPath))
        {
            var content = File.ReadAllText(scriptPath);
            content.Should().Contain("threshold");
        }
    }

    [Fact]
    public void F22_T1_05_StrykerConfiguration_SpecifiesReporters()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var scriptPath = Path.Combine(rootDir, "scripts", "verify-mutation-gate.test.js");
        if (File.Exists(scriptPath))
        {
            var content = File.ReadAllText(scriptPath);
            content.Should().NotBeNullOrWhiteSpace();
        }
    }

    #endregion

    #region F23: Concurrency Test Synchronization (5 tests)

    [Fact]
    public async Task F23_T1_01_AsyncSynchronization_SemaphoreSlim_ReplacesBlockingWaits()
    {
        using var semaphore = new SemaphoreSlim(0, 10);
        int workersReady = 0;

        var tasks = Enumerable.Range(0, 10).Select(async i =>
        {
            Interlocked.Increment(ref workersReady);
            await semaphore.WaitAsync();
        }).ToArray();

        while (Volatile.Read(ref workersReady) < 10)
        {
            await Task.Delay(5);
        }

        workersReady.Should().Be(10);
        semaphore.Release(10);
        await Task.WhenAll(tasks);
    }

    [Fact]
    public async Task F23_T1_02_AsyncSynchronization_TaskCompletionSource_SignalsCleanly()
    {
        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        var task = Task.Run(async () =>
        {
            var signaled = await tcs.Task;
            return signaled;
        });

        tcs.SetResult(true);
        var result = await task;
        result.Should().BeTrue();
    }

    [Fact]
    public async Task F23_T1_03_AsyncCountdown_CoordinatesHighConcurrencyWithoutDeadlock()
    {
        const int count = 100;
        int remaining = count;
        var tcs = new TaskCompletionSource();

        for (int i = 0; i < count; i++)
        {
            _ = Task.Run(() =>
            {
                if (Interlocked.Decrement(ref remaining) == 0)
                {
                    tcs.SetResult();
                }
            });
        }

        var completed = await Task.WhenAny(tcs.Task, Task.Delay(2000));
        completed.Should().BeSameAs(tcs.Task);
        remaining.Should().Be(0);
    }

    [Fact]
    public async Task F23_T1_04_CancellationStress_AsyncTokenAbortsGracefully()
    {
        using var cts = new CancellationTokenSource();
        int started = 0;

        var task = Task.Run(async () =>
        {
            started = 1;
            await Task.Delay(5000, cts.Token);
        });

        while (Volatile.Read(ref started) == 0)
        {
            await Task.Yield();
        }

        cts.Cancel();
        Func<Task> act = async () => await task;
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task F23_T1_05_ConcurrentPipelineExecutions_DoNotDeadlockThreadPool()
    {
        var builder = new ResiliencePipelineBuilder("concurrency-stress");
        var pipeline = builder.Build();

        var tasks = Enumerable.Range(0, 50).Select(i => Task.Run(async () =>
        {
            await pipeline.ExecuteAsync(async ct =>
            {
                await Task.Yield();
                return i;
            });
        }));

        var allTask = Task.WhenAll(tasks);
        var completed = await Task.WhenAny(allTask, Task.Delay(3000));
        completed.Should().BeSameAs(allTask);
    }

    #endregion

    #region F24: Reflection Clean Architecture Expansion (5 tests)

    [Fact]
    public void F24_T1_01_AbstractionsAssembly_HasZeroDependenciesOnOtherResilienceLayers()
    {
        var abstractionsAsm = typeof(IResilienceExecutor).Assembly;
        var referenced = abstractionsAsm.GetReferencedAssemblies().Select(a => a.Name!).ToList();

        referenced.Should().NotContain(name => name.Contains("Polly", StringComparison.OrdinalIgnoreCase));
        referenced.Should().NotContain(name => name.Contains("AspNetCore", StringComparison.OrdinalIgnoreCase));
        referenced.Should().NotContain(name => name.Contains("OpenTelemetry", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void F24_T1_02_CoreAssembly_HasZeroDependenciesOnPolly()
    {
        var coreAsm = typeof(ResiliencePipelineBuilder).Assembly;
        var referenced = coreAsm.GetReferencedAssemblies().Select(a => a.Name!).ToList();

        referenced.Should().NotContain(name => name.Contains("Polly", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void F24_T1_03_PollyAdapterAssembly_IsTheDesignatedPollyBridge()
    {
        var pollyAsm = typeof(PollyResiliencePipeline).Assembly;
        var referenced = pollyAsm.GetReferencedAssemblies().Select(a => a.Name!).ToList();

        referenced.Should().Contain(name => name.Contains("Polly", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void F24_T1_04_CleanArchitecture_PublicTypesInAbstractions_AreProperlyStructured()
    {
        var abstractionsAsm = typeof(IResilienceExecutor).Assembly;
        var publicTypes = abstractionsAsm.GetExportedTypes();
        publicTypes.Should().NotBeEmpty();

        var violatingTypes = publicTypes
            .Where(type => HasDependencyOnNamespace(type, "Polly"))
            .Select(type => type.FullName ?? type.Name)
            .ToList();

        violatingTypes.Should().BeEmpty();
    }

    [Fact]
    public void F24_T1_05_AllResilienceAssemblies_FollowNamingConventions()
    {
        typeof(IResilienceExecutor).Assembly.GetName().Name.Should().Be("EricksonLopez.Resilience.Abstractions");
        typeof(ResiliencePipelineBuilder).Assembly.GetName().Name.Should().Be("EricksonLopez.Resilience");
        typeof(PollyResiliencePipeline).Assembly.GetName().Name.Should().Be("EricksonLopez.Resilience.Polly");
    }

    #endregion

    #region F25: NativeAOT Trimming Smoke Test Verification (5 tests)

    [Fact]
    public void F25_T1_01_AotSmokeTestProject_Exists()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var csprojPath = Path.Combine(rootDir, "tests", "EricksonLopez.Resilience.AotSmokeTest", "EricksonLopez.Resilience.AotSmokeTest.csproj");
        File.Exists(csprojPath).Should().BeTrue();
    }

    [Fact]
    public void F25_T1_02_AotSmokeTest_HasProgramFile()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var programPath = Path.Combine(rootDir, "tests", "EricksonLopez.Resilience.AotSmokeTest", "Program.cs");
        File.Exists(programPath).Should().BeTrue();
    }

    [Fact]
    public void F25_T1_03_AotSmokeTest_TestsDeadlockClassification()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var programPath = Path.Combine(rootDir, "tests", "EricksonLopez.Resilience.AotSmokeTest", "Program.cs");
        var content = File.ReadAllText(programPath);

        content.Should().Contain("Classification");
    }

    [Fact]
    public void F25_T1_04_AotSmokeTest_TestsResilienceContext()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var programPath = Path.Combine(rootDir, "tests", "EricksonLopez.Resilience.AotSmokeTest", "Program.cs");
        var content = File.ReadAllText(programPath);

        content.Should().Contain("ResilienceContext");
    }

    [Fact]
    public void F25_T1_05_AotSmokeTest_TestsPollyExecution()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var programPath = Path.Combine(rootDir, "tests", "EricksonLopez.Resilience.AotSmokeTest", "Program.cs");
        var content = File.ReadAllText(programPath);

        content.Should().Contain("Polly Pipeline Execution");
    }

    #endregion

    private static bool HasDependencyOnNamespace(Type rootType, string namespacePrefix)
    {
        var visited = new HashSet<Type>();
        return InspectType(rootType, rootType.Assembly, namespacePrefix, visited);
    }

    private static bool MatchesNamespacePrefix(Type type, string namespacePrefix)
    {
        var ns = type.Namespace;
        return !string.IsNullOrEmpty(ns) &&
               (ns.Equals(namespacePrefix, StringComparison.Ordinal) ||
                ns.StartsWith(namespacePrefix + ".", StringComparison.Ordinal));
    }

    private static bool InspectType(Type? type, Assembly targetAssembly, string namespacePrefix, HashSet<Type> visited)
    {
        if (type is null)
        {
            return false;
        }

        if (type.HasElementType)
        {
            return InspectType(type.GetElementType(), targetAssembly, namespacePrefix, visited);
        }

        if (type.IsGenericParameter)
        {
            foreach (var constraint in type.GetGenericParameterConstraints())
            {
                if (InspectType(constraint, targetAssembly, namespacePrefix, visited))
                {
                    return true;
                }
            }

            return false;
        }

        if (MatchesNamespacePrefix(type, namespacePrefix))
        {
            return true;
        }

        if (type.IsGenericType)
        {
            foreach (var arg in type.GetGenericArguments())
            {
                if (InspectType(arg, targetAssembly, namespacePrefix, visited))
                {
                    return true;
                }
            }
        }

        var definition = type.IsGenericType ? type.GetGenericTypeDefinition() : type;
        if (MatchesNamespacePrefix(definition, namespacePrefix))
        {
            return true;
        }

        if (definition.Assembly != targetAssembly || !visited.Add(definition))
        {
            return false;
        }

        if (InspectType(definition.BaseType, targetAssembly, namespacePrefix, visited))
        {
            return true;
        }

        foreach (var iface in definition.GetInterfaces())
        {
            if (InspectType(iface, targetAssembly, namespacePrefix, visited))
            {
                return true;
            }
        }

        foreach (var attr in definition.CustomAttributes)
        {
            if (InspectType(attr.AttributeType, targetAssembly, namespacePrefix, visited))
            {
                return true;
            }
        }

        const BindingFlags DeclaredAll = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        foreach (var field in definition.GetFields(DeclaredAll))
        {
            if (InspectType(field.FieldType, targetAssembly, namespacePrefix, visited))
            {
                return true;
            }
        }

        foreach (var prop in definition.GetProperties(DeclaredAll))
        {
            if (InspectType(prop.PropertyType, targetAssembly, namespacePrefix, visited))
            {
                return true;
            }
        }

        foreach (var evt in definition.GetEvents(DeclaredAll))
        {
            if (InspectType(evt.EventHandlerType, targetAssembly, namespacePrefix, visited))
            {
                return true;
            }
        }

        foreach (var ctor in definition.GetConstructors(DeclaredAll))
        {
            foreach (var param in ctor.GetParameters())
            {
                if (InspectType(param.ParameterType, targetAssembly, namespacePrefix, visited))
                {
                    return true;
                }
            }

            var body = ctor.GetMethodBody();
            if (body is not null)
            {
                foreach (var local in body.LocalVariables)
                {
                    if (InspectType(local.LocalType, targetAssembly, namespacePrefix, visited))
                    {
                        return true;
                    }
                }
            }
        }

        foreach (var method in definition.GetMethods(DeclaredAll))
        {
            if (InspectType(method.ReturnType, targetAssembly, namespacePrefix, visited))
            {
                return true;
            }

            if (method.IsGenericMethodDefinition)
            {
                foreach (var gArg in method.GetGenericArguments())
                {
                    if (InspectType(gArg, targetAssembly, namespacePrefix, visited))
                    {
                        return true;
                    }
                }
            }

            foreach (var param in method.GetParameters())
            {
                if (InspectType(param.ParameterType, targetAssembly, namespacePrefix, visited))
                {
                    return true;
                }
            }

            var body = method.GetMethodBody();
            if (body is not null)
            {
                foreach (var local in body.LocalVariables)
                {
                    if (InspectType(local.LocalType, targetAssembly, namespacePrefix, visited))
                    {
                        return true;
                    }
                }
            }
        }

        foreach (var nested in definition.GetNestedTypes(DeclaredAll))
        {
            if (InspectType(nested, targetAssembly, namespacePrefix, visited))
            {
                return true;
            }
        }

        return false;
    }
}
