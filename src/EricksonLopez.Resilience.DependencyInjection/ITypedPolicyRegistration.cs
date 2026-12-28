// Copyright © Erickson Lopez. MIT License.
using System;
using EricksonLopez.Resilience.Registry;
using Microsoft.Extensions.DependencyInjection;

namespace EricksonLopez.Resilience.DependencyInjection;

/// <summary>
/// Defines an internal registration contract for compiling and registering typed resilience policies into <see cref="ResiliencePipelineRegistry"/>.
/// </summary>
internal interface ITypedPolicyRegistration
{
    /// <summary>
    /// Gets the unique logical policy name.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Gets the result type of the pipeline.
    /// </summary>
    Type ResultType { get; }

    /// <summary>
    /// Registers DI service descriptors for direct and keyed <see cref="IResiliencePipeline{TResult}"/> resolution.
    /// </summary>
    /// <param name="services">The target service collection.</param>
    void RegisterServices(IServiceCollection services);

    /// <summary>
    /// Compiles the typed pipeline and registers it into the provided <see cref="ResiliencePipelineRegistry"/>.
    /// </summary>
    /// <param name="registry">The runtime pipeline registry.</param>
    /// <param name="serviceProvider">The service provider for dependency resolution during compilation.</param>
    void CompileAndRegister(ResiliencePipelineRegistry registry, IServiceProvider serviceProvider);
}
