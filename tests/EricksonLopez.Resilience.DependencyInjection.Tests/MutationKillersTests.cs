// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Resilience.Builder;
using EricksonLopez.Resilience.DependencyInjection;
using EricksonLopez.Resilience.Options;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EricksonLopez.Resilience.DependencyInjection.Tests;

public sealed class MutationKillersTests
{
    [Fact]
    public async Task AddEricksonLopezResilience_And_AddResiliencePipeline_GuardClausesAndKeyedDirectResolutions_WorkEndToEnd()
    {
        // Guard clauses on ResilienceOptions.AddPipeline<T>
        var opts = new ResilienceOptions();
        ((Action)(() => opts.AddPipeline<string>(null!, _ => { }))).Should().Throw<ArgumentException>();
        ((Action)(() => opts.AddPipeline<string>("   ", _ => { }))).Should().Throw<ArgumentException>();
        ((Action)(() => opts.AddPipeline<string>("p", null!))).Should().Throw<ArgumentNullException>();

        // Direct guard clauses on NamedTypedPolicyRegistration<T> constructors
        ((Action)(() => _ = new NamedTypedPolicyRegistration<string>(null!, _ => { }))).Should().Throw<ArgumentException>();
        ((Action)(() => _ = new NamedTypedPolicyRegistration<string>("  ", _ => { }))).Should().Throw<ArgumentException>();
        ((Action)(() => _ = new NamedTypedPolicyRegistration<string>("p", (Action<ResiliencePipelineBuilder<string>>)null!))).Should().Throw<ArgumentNullException>();
        ((Action)(() => _ = new NamedTypedPolicyRegistration<string>(null!, (_, _) => { }))).Should().Throw<ArgumentException>();
        ((Action)(() => _ = new NamedTypedPolicyRegistration<string>("  ", (_, _) => { }))).Should().Throw<ArgumentException>();
        ((Action)(() => _ = new NamedTypedPolicyRegistration<string>("p", (Action<ResiliencePipelineBuilder<string>, IServiceProvider>)null!))).Should().Throw<ArgumentNullException>();

        // Guard clauses on AddResiliencePipeline<T> (both overloads) — verify null services throws BEFORE evaluating null configure!
        IServiceCollection? nullServices = null;
        var services = new ServiceCollection();
        ((Action)(() => nullServices!.AddResiliencePipeline<string>("p", (Action<ResiliencePipelineBuilder<string>>)null!))).Should().Throw<ArgumentNullException>().WithParameterName("services");
        ((Action)(() => services.AddResiliencePipeline<string>(null!, _ => { }))).Should().Throw<ArgumentException>().WithParameterName("policyName");
        ((Action)(() => services.AddResiliencePipeline<string>("  ", _ => { }))).Should().Throw<ArgumentException>().WithParameterName("policyName");
        ((Action)(() => services.AddResiliencePipeline<string>("p", (Action<ResiliencePipelineBuilder<string>>)null!))).Should().Throw<ArgumentNullException>().WithParameterName("configure");

        ((Action)(() => nullServices!.AddResiliencePipeline<int>("p", (Action<ResiliencePipelineBuilder<int>, IServiceProvider>)null!))).Should().Throw<ArgumentNullException>().WithParameterName("services");
        ((Action)(() => services.AddResiliencePipeline<int>(null!, (_, _) => { }))).Should().Throw<ArgumentException>().WithParameterName("policyName");
        ((Action)(() => services.AddResiliencePipeline<int>("  ", (_, _) => { }))).Should().Throw<ArgumentException>().WithParameterName("policyName");
        ((Action)(() => services.AddResiliencePipeline<int>("p", (Action<ResiliencePipelineBuilder<int>, IServiceProvider>)null!))).Should().Throw<ArgumentNullException>().WithParameterName("configure");

        // End-to-end DI registration & resolution (unkeyed + keyed) for ResilienceOptions.AddPipeline<T> AND AddResiliencePipeline<T>
        var hostServices = new ServiceCollection();
        hostServices.AddSingleton("injected-prefix");
        hostServices.AddEricksonLopezResilience(o =>
        {
            o.AddPipeline<string>("opt-typed-1", b => b.AddFallback(new FallbackStrategyOptions<string>
            {
                FallbackAction = _ => ValueTask.FromResult("fb-1")
            }));
            o.AddPipeline<double>("opt-typed-sp", b =>
            {
                b.AddFallback(new FallbackStrategyOptions<double>
                {
                    FallbackAction = _ => ValueTask.FromResult(3.14)
                });
            });
        });

        hostServices.AddResiliencePipeline<int>("ext-typed-1", b => b.AddFallback(new FallbackStrategyOptions<int>
        {
            FallbackAction = _ => ValueTask.FromResult(42)
        }));
        hostServices.AddResiliencePipeline<long>("ext-typed-sp", (b, sp) =>
        {
            sp.GetRequiredService<string>().Should().Be("injected-prefix");
            b.AddFallback(new FallbackStrategyOptions<long>
            {
                FallbackAction = _ => ValueTask.FromResult(999L)
            });
        });

        await using var spBuilt = hostServices.BuildServiceProvider();

        // Direct & keyed resolutions verify RegisterServices and CompileAndRegister lines!
        var pStrDirect = spBuilt.GetRequiredService<IResiliencePipeline<string>>();
        var pStrKeyed = spBuilt.GetRequiredKeyedService<IResiliencePipeline<string>>("opt-typed-1");
        (await pStrDirect.ExecuteAsync(_ => throw new TimeoutException())).Should().Be("fb-1");
        (await pStrKeyed.ExecuteAsync(_ => throw new TimeoutException())).Should().Be("fb-1");

        var pDblDirect = spBuilt.GetRequiredService<IResiliencePipeline<double>>();
        var pDblKeyed = spBuilt.GetRequiredKeyedService<IResiliencePipeline<double>>("opt-typed-sp");
        (await pDblDirect.ExecuteAsync(_ => throw new TimeoutException())).Should().Be(3.14);
        (await pDblKeyed.ExecuteAsync(_ => throw new TimeoutException())).Should().Be(3.14);

        var pIntDirect = spBuilt.GetRequiredService<IResiliencePipeline<int>>();
        var pIntKeyed = spBuilt.GetRequiredKeyedService<IResiliencePipeline<int>>("ext-typed-1");
        (await pIntDirect.ExecuteAsync(_ => throw new TimeoutException())).Should().Be(42);
        (await pIntKeyed.ExecuteAsync(_ => throw new TimeoutException())).Should().Be(42);

        var pLongDirect = spBuilt.GetRequiredService<IResiliencePipeline<long>>();
        var pLongKeyed = spBuilt.GetRequiredKeyedService<IResiliencePipeline<long>>("ext-typed-sp");
        (await pLongDirect.ExecuteAsync(_ => throw new TimeoutException())).Should().Be(999L);
        (await pLongKeyed.ExecuteAsync(_ => throw new TimeoutException())).Should().Be(999L);
    }

    [Fact]
    public void BindOptions_Order_And_MaxSafeTimeSpanBoundaries_AreEnforcedExactly()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["RetryWithOrder:Order"] = "-5",
                ["RetryNoOrder:MaxRetryAttempts"] = "2",
                ["TimeoutAtBoundarySec:TimeoutSeconds"] = "9000000000",
                ["TimeoutOverMaxSec:TimeoutSeconds"] = "9000000001",
                ["TimeoutAtBoundaryMs:TimeoutMilliseconds"] = "9000000000000",
                ["TimeoutOverMaxMs:TimeoutMilliseconds"] = "9000000000001"
            })
            .Build();

        config.GetSection("RetryWithOrder").BindRetryOptions().Order.Should().Be(-5);
        config.GetSection("RetryNoOrder").BindRetryOptions().Order.Should().Be(0);

        config.GetSection("TimeoutAtBoundarySec").BindTimeoutOptions().Timeout.Should().Be(TimeSpan.FromSeconds(9_000_000_000d));
        // Over max safe seconds falls back to default 30s without throwing OverflowException
        config.GetSection("TimeoutOverMaxSec").BindTimeoutOptions().Timeout.Should().Be(TimeSpan.FromSeconds(30));

        config.GetSection("TimeoutAtBoundaryMs").BindTimeoutOptions().Timeout.Should().Be(TimeSpan.FromMilliseconds(9_000_000_000_000d));
        // Over max safe milliseconds falls back to default 30s without throwing OverflowException
        config.GetSection("TimeoutOverMaxMs").BindTimeoutOptions().Timeout.Should().Be(TimeSpan.FromSeconds(30));
    }
}
