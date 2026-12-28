// Copyright © Erickson Lopez. MIT License.
using System.Diagnostics.CodeAnalysis;

namespace EricksonLopez.Resilience.Builder;

/// <summary>
/// Defines a compiler capable of translating any <see cref="ResiliencePipelineBuilder{TResult}"/> into an <see cref="IResiliencePipeline{TResult}"/>.
/// </summary>
public interface ITypedPipelineCompiler
{
    /// <summary>
    /// Compiles a typed resilience pipeline builder into an executable pipeline.
    /// </summary>
    /// <typeparam name="TResult">The result type of the pipeline.</typeparam>
    /// <param name="builder">The typed builder to compile.</param>
    /// <returns>The compiled typed pipeline.</returns>
    IResiliencePipeline<TResult> Compile<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] TResult>(ResiliencePipelineBuilder<TResult> builder);
}
