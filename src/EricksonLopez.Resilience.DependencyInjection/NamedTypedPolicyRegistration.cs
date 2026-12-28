// Copyright © Erickson Lopez. MIT License.
using System;
using System.Diagnostics.CodeAnalysis;
using EricksonLopez.Resilience.Builder;
using EricksonLopez.Resilience.Registry;
using Microsoft.Extensions.DependencyInjection;

namespace EricksonLopez.Resilience.DependencyInjection;

/// <summary>
/// Represents an internal registration for a named strongly-typed resilience pipeline configured via a delegate.
/// </summary>
/// <typeparam name="TResult">The result type of the pipeline.</typeparam>
internal sealed class NamedTypedPolicyRegistration<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] TResult> : ITypedPolicyRegistration
{
    public NamedTypedPolicyRegistration(string policyName, Action<ResiliencePipelineBuilder<TResult>> configure)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(policyName);
        ArgumentNullException.ThrowIfNull(configure);

        Name = policyName;
        Configure = (builder, _) => configure(builder);
    }

    public NamedTypedPolicyRegistration(string policyName, Action<ResiliencePipelineBuilder<TResult>, IServiceProvider> configure)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(policyName);
        ArgumentNullException.ThrowIfNull(configure);

        Name = policyName;
        Configure = configure;
    }

    public string Name { get; }

    public Type ResultType => typeof(TResult);

    public Action<ResiliencePipelineBuilder<TResult>, IServiceProvider> Configure { get; }

    public void RegisterServices(IServiceCollection services)
    {
        var policyName = Name;
        services.AddSingleton<IResiliencePipeline<TResult>>(sp =>
            sp.GetRequiredService<IResiliencePipelineRegistry>().GetPipeline<TResult>(policyName));
        services.AddKeyedSingleton<IResiliencePipeline<TResult>>(policyName, (sp, key) =>
            sp.GetRequiredService<IResiliencePipelineRegistry>().GetPipeline<TResult>((string)key!));
    }

    public void CompileAndRegister(ResiliencePipelineRegistry registry, IServiceProvider serviceProvider)
    {
        var builder = new ResiliencePipelineBuilder<TResult>(Name);
        Configure(builder, serviceProvider);
        var pipeline = builder.Build();
        registry.Register(Name, pipeline);
    }
}
