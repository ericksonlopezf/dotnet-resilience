// Copyright © Erickson Lopez. MIT License.
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Resilience;
using Xunit;

namespace EricksonLopez.Resilience.Abstractions.Tests;

public sealed class ResilienceExecutionContextScopeTests
{
    [Fact]
    public void CurrentToken_WhenNoScopeActive_ReturnsCancellationTokenNone()
    {
        ResilienceExecutionContextScope.CurrentToken.Should().Be(CancellationToken.None);
        ResilienceExecutionContextScope.HasCurrentToken.Should().BeFalse();
    }

    [Fact]
    public void SetCurrentToken_SetsCurrentToken_WithinScope()
    {
        using var cts = new CancellationTokenSource();
        using (ResilienceExecutionContextScope.SetCurrentToken(cts.Token))
        {
            ResilienceExecutionContextScope.CurrentToken.Should().Be(cts.Token);
            ResilienceExecutionContextScope.HasCurrentToken.Should().BeTrue();
        }
    }

    [Fact]
    public void Dispose_RestoresPreviousToken_WhenExitingScope()
    {
        using var cts = new CancellationTokenSource();
        using (ResilienceExecutionContextScope.SetCurrentToken(cts.Token))
        {
            ResilienceExecutionContextScope.CurrentToken.Should().Be(cts.Token);
        }

        ResilienceExecutionContextScope.CurrentToken.Should().Be(CancellationToken.None);
        ResilienceExecutionContextScope.HasCurrentToken.Should().BeFalse();
    }

    [Fact]
    public void SetCurrentToken_NestedScopes_RestoresEnclosingTokensInLifoOrder()
    {
        using var cts1 = new CancellationTokenSource();
        using var cts2 = new CancellationTokenSource();
        using var cts3 = new CancellationTokenSource();

        ResilienceExecutionContextScope.CurrentToken.Should().Be(CancellationToken.None);

        using (ResilienceExecutionContextScope.SetCurrentToken(cts1.Token))
        {
            ResilienceExecutionContextScope.CurrentToken.Should().Be(cts1.Token);

            using (ResilienceExecutionContextScope.SetCurrentToken(cts2.Token))
            {
                ResilienceExecutionContextScope.CurrentToken.Should().Be(cts2.Token);

                using (ResilienceExecutionContextScope.SetCurrentToken(cts3.Token))
                {
                    ResilienceExecutionContextScope.CurrentToken.Should().Be(cts3.Token);
                }

                ResilienceExecutionContextScope.CurrentToken.Should().Be(cts2.Token);
            }

            ResilienceExecutionContextScope.CurrentToken.Should().Be(cts1.Token);
        }

        ResilienceExecutionContextScope.CurrentToken.Should().Be(CancellationToken.None);
    }

    [Fact]
    public async Task AsyncFlow_PreservesCurrentToken_AcrossAsyncYieldAndDelay()
    {
        using var cts = new CancellationTokenSource();
        using (ResilienceExecutionContextScope.SetCurrentToken(cts.Token))
        {
            await Task.Yield();
            ResilienceExecutionContextScope.CurrentToken.Should().Be(cts.Token);

            await Task.Delay(10);
            ResilienceExecutionContextScope.CurrentToken.Should().Be(cts.Token);
        }
    }

    [Fact]
    public async Task ThreadIsolation_ConcurrentTasks_DoNotInterfereWithEachOthersTokens()
    {
        var tasks = Enumerable.Range(1, 30).Select(async _ =>
        {
            using var cts = new CancellationTokenSource();
            using (ResilienceExecutionContextScope.SetCurrentToken(cts.Token))
            {
                await Task.Delay(Random.Shared.Next(1, 15));
                ResilienceExecutionContextScope.CurrentToken.Should().Be(cts.Token);
            }
        });

        await Task.WhenAll(tasks);
        ResilienceExecutionContextScope.CurrentToken.Should().Be(CancellationToken.None);
    }

    [Fact]
    public void Dispose_WhenCalledMultipleTimes_IsIdempotent()
    {
        using var cts = new CancellationTokenSource();
        var scope = ResilienceExecutionContextScope.SetCurrentToken(cts.Token);

        scope.Dispose();
        var actSecondDispose = () => scope.Dispose();

        actSecondDispose.Should().NotThrow();
        ResilienceExecutionContextScope.CurrentToken.Should().Be(CancellationToken.None);
    }

    [Fact]
    public void DefaultTokenScope_Dispose_DoesNotThrowOrCorruptAmbientState()
    {
        default(ResilienceExecutionContextScope.TokenScope).Dispose();
        ResilienceExecutionContextScope.CurrentToken.Should().Be(CancellationToken.None);
    }

    [Fact]
    public void GetCurrentOrDefault_WhenScopeActive_ReturnsAmbientToken()
    {
        using var cts = new CancellationTokenSource();
        using (ResilienceExecutionContextScope.SetCurrentToken(cts.Token))
        {
            var fallback = new CancellationToken(true);
            ResilienceExecutionContextScope.GetCurrentOrDefault(fallback).Should().Be(cts.Token);
        }
    }

    [Fact]
    public void GetCurrentOrDefault_WhenNoScopeActive_ReturnsFallbackToken()
    {
        var fallback = new CancellationToken(true);
        ResilienceExecutionContextScope.GetCurrentOrDefault(fallback).Should().Be(fallback);
    }

    [Fact]
    public void TokenScope_EqualityAndInequality_WorksCorrectly()
    {
        var scope1 = default(ResilienceExecutionContextScope.TokenScope);
        var scope2 = default(ResilienceExecutionContextScope.TokenScope);

        (scope1 == scope2).Should().BeTrue();
        (scope1 != scope2).Should().BeFalse();
        scope1.Equals((object)scope2).Should().BeTrue();
        scope1.GetHashCode().Should().Be(scope2.GetHashCode());

        using var cts = new CancellationTokenSource();
        var scope3 = ResilienceExecutionContextScope.SetCurrentToken(cts.Token);
        (scope1 == scope3).Should().BeFalse();
        (scope1 != scope3).Should().BeTrue();
        scope3.Dispose();
    }
}
