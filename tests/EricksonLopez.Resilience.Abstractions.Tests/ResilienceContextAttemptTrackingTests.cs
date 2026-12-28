// Copyright © Erickson Lopez. MIT License.
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Resilience;
using Xunit;

namespace EricksonLopez.Resilience.Abstractions.Tests;

public sealed class ResilienceContextAttemptTrackingTests
{
    [Fact]
    public void NewContext_WhenCreated_HasDefaultAttemptNumberOne()
    {
        var context = ResilienceContext.Create("test-policy");
        context.AttemptNumber.Should().Be(1);
    }

    [Fact]
    public void WithAttemptNumber_ReturnsNewInstance_WithSpecifiedAttemptNumber()
    {
        var original = ResilienceContext.Create("test-policy");
        var updated = original.WithAttemptNumber(3);

        updated.Should().NotBeSameAs(original);
        updated.AttemptNumber.Should().Be(3);
        original.AttemptNumber.Should().Be(1); // Immutability guarantee
    }

    [Fact]
    public void WithAttemptNumber_WhenSameValue_ReturnsSameInstanceZeroAlloc()
    {
        var original = ResilienceContext.Create("test-policy", attemptNumber: 2);
        var updated = original.WithAttemptNumber(2);

        updated.Should().BeSameAs(original);
    }

    [Fact]
    public void WithAttemptNumber_WhenUpdated_PreservesAllMetadataAndCustomProperties()
    {
        using var cts = new CancellationTokenSource();
        var original = new ResilienceContext(
            policyName: "PolicyA",
            operationName: "OperationB",
            correlationId: "Corr123",
            tenantId: "TenantXYZ",
            attemptNumber: 1,
            cancellationToken: cts.Token);
        original.SetProperty("PropKey", "PropVal");

        var updated = original.WithAttemptNumber(5);

        updated.PolicyName.Should().Be("PolicyA");
        updated.OperationName.Should().Be("OperationB");
        updated.CorrelationId.Should().Be("Corr123");
        updated.TenantId.Should().Be("TenantXYZ");
        updated.CancellationToken.Should().Be(cts.Token);
        updated.AttemptNumber.Should().Be(5);
        updated.TryGetProperty("PropKey", out string? propVal).Should().BeTrue();
        propVal.Should().Be("PropVal");
    }

    [Fact]
    public async Task ConcurrentHedgingSimulation_CopyOnWrite_PreventsDataRace()
    {
        var sharedContext = ResilienceContext.Create("hedged-shared-policy");

        var tasks = Enumerable.Range(1, 50).Select(attempt => Task.Run(async () =>
        {
            var attemptContext = sharedContext.WithAttemptNumber(attempt);
            await Task.Delay(Random.Shared.Next(1, 10));
            attemptContext.AttemptNumber.Should().Be(attempt);
        }));

        await Task.WhenAll(tasks);
        sharedContext.AttemptNumber.Should().Be(1); // Root context completely unmutated
    }

    [Fact]
    public void ChainedWithCalls_WhenCombined_PreservesAttemptNumberAndProperties()
    {
        var context = ResilienceContext.Create("policy", attemptNumber: 2)
            .WithOperationName("op2")
            .WithCorrelationId("corr2");

        context.AttemptNumber.Should().Be(2);
        context.OperationName.Should().Be("op2");
        context.CorrelationId.Should().Be("corr2");
    }

    [Fact]
    public void WithAttemptNumber_WithNegativeValue_ThrowsArgumentOutOfRangeException()
    {
        var context = ResilienceContext.Create("policy");
        var act = () => context.WithAttemptNumber(-1);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void ConstructorOverload_WithAttemptNumber_SetsValue()
    {
        var context = new ResilienceContext("policy", "op", "corr", "tenant", 4);
        context.AttemptNumber.Should().Be(4);
        context.PolicyName.Should().Be("policy");
        context.OperationName.Should().Be("op");
    }

    [Fact]
    public void ConstructorOverload_WithNegativeAttemptNumber_ThrowsArgumentOutOfRangeException()
    {
        var act = () => new ResilienceContext("policy", "op", "corr", "tenant", -1);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void CreateOverload_WithAttemptNumber_SetsValue()
    {
        var context = ResilienceContext.Create("policy", 3);
        context.AttemptNumber.Should().Be(3);
    }
}
