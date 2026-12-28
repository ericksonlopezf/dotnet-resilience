// Copyright © Erickson Lopez. MIT License.
using System;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Resilience.Builder;
using EricksonLopez.Resilience.Exceptions;
using EricksonLopez.Resilience.Options;
using Xunit;

namespace EricksonLopez.Resilience.Tests.Validation;

public sealed class ResilienceStrategyValidatorTests
{
    private sealed class TestRateLimiter : System.Threading.RateLimiting.RateLimiter
    {
        public override TimeSpan? IdleDuration => null;
        public override System.Threading.RateLimiting.RateLimiterStatistics? GetStatistics() => null;
        protected override System.Threading.RateLimiting.RateLimitLease AttemptAcquireCore(int permitCount) => throw new NotImplementedException();
        protected override ValueTask<System.Threading.RateLimiting.RateLimitLease> AcquireAsyncCore(int permitCount, CancellationToken cancellationToken) => throw new NotImplementedException();
    }

    // F17: ConcurrencyLimiter Validation Window Tests

    [Fact]
    public void ValidateRateLimiterOptions_ConcurrencyLimiter_WithZeroWindow_DoesNotThrow()
    {
        var options = new RateLimiterStrategyOptions
        {
            LimiterType = RateLimiterType.Concurrency,
            PermitLimit = 10,
            Window = TimeSpan.Zero
        };

        var act = () => ResilienceStrategyValidator.ValidateRateLimiterOptions(options);
        act.Should().NotThrow();
    }

    [Fact]
    public void ValidateRateLimiterOptions_ConcurrencyLimiter_WithDefaultWindow_DoesNotThrow()
    {
        var options = new RateLimiterStrategyOptions
        {
            LimiterType = RateLimiterType.Concurrency,
            PermitLimit = 5
        };

        var act = () => ResilienceStrategyValidator.ValidateRateLimiterOptions(options);
        act.Should().NotThrow();
    }

    [Fact]
    public void ValidateRateLimiterOptions_ConcurrencyLimiter_WithNegativeWindow_ThrowsResilienceConfigurationException()
    {
        var options = new RateLimiterStrategyOptions
        {
            LimiterType = RateLimiterType.Concurrency,
            PermitLimit = 10,
            Window = TimeSpan.FromSeconds(-5)
        };

        var act = () => ResilienceStrategyValidator.ValidateRateLimiterOptions(options);
        act.Should().Throw<ResilienceConfigurationException>()
            .WithMessage("RateLimiter Window cannot be negative.");
    }

    [Theory]
    [InlineData(RateLimiterType.SlidingWindow)]
    [InlineData(RateLimiterType.FixedWindow)]
    [InlineData(RateLimiterType.TokenBucket)]
    public void ValidateRateLimiterOptions_WindowBasedLimiters_WithZeroWindow_ThrowsResilienceConfigurationException(RateLimiterType type)
    {
        var options = new RateLimiterStrategyOptions
        {
            LimiterType = type,
            PermitLimit = 10,
            Window = TimeSpan.Zero
        };

        var act = () => ResilienceStrategyValidator.ValidateRateLimiterOptions(options);
        act.Should().Throw<ResilienceConfigurationException>()
            .WithMessage("RateLimiter Window must be greater than TimeSpan.Zero.");
    }

    [Fact]
    public void ValidateRateLimiterOptions_WithCustomRateLimiter_BypassesOptionsValidation()
    {
        var customLimiter = new TestRateLimiter();
        var options = new RateLimiterStrategyOptions
        {
            CustomRateLimiter = customLimiter,
            PermitLimit = -1,
            Window = TimeSpan.Zero
        };

        var act = () => ResilienceStrategyValidator.ValidateRateLimiterOptions(options);
        act.Should().NotThrow();
    }

    [Fact]
    public void ValidateRateLimiterOptions_PermitLimitZeroOrNegative_ThrowsResilienceConfigurationException()
    {
        var optionsZero = new RateLimiterStrategyOptions { PermitLimit = 0 };
        var optionsNeg = new RateLimiterStrategyOptions { PermitLimit = -1 };

        var actZero = () => ResilienceStrategyValidator.ValidateRateLimiterOptions(optionsZero);
        var actNeg = () => ResilienceStrategyValidator.ValidateRateLimiterOptions(optionsNeg);

        actZero.Should().Throw<ResilienceConfigurationException>()
            .WithMessage("RateLimiter PermitLimit must be greater than 0.");
        actNeg.Should().Throw<ResilienceConfigurationException>()
            .WithMessage("RateLimiter PermitLimit must be greater than 0.");
    }

    [Fact]
    public void ValidateRateLimiterOptions_QueueLimitNegative_ThrowsResilienceConfigurationException()
    {
        var options = new RateLimiterStrategyOptions { QueueLimit = -1 };
        var act = () => ResilienceStrategyValidator.ValidateRateLimiterOptions(options);

        act.Should().Throw<ResilienceConfigurationException>()
            .WithMessage("RateLimiter QueueLimit cannot be negative.");
    }

    // F18: CircuitBreaker BreakDuration Relaxation Tests

    [Fact]
    public void ValidateCircuitBreakerOptions_With10MillisecondsBreakDuration_DoesNotThrow()
    {
        var options = new CircuitBreakerStrategyOptions
        {
            BreakDuration = TimeSpan.FromMilliseconds(10)
        };

        var act = () => ResilienceStrategyValidator.ValidateCircuitBreakerOptions(options);
        act.Should().NotThrow();
    }

    [Fact]
    public void ValidateCircuitBreakerOptions_With50MillisecondsBreakDuration_DoesNotThrow()
    {
        var options = new CircuitBreakerStrategyOptions
        {
            BreakDuration = TimeSpan.FromMilliseconds(50)
        };

        var act = () => ResilienceStrategyValidator.ValidateCircuitBreakerOptions(options);
        act.Should().NotThrow();
    }

    [Fact]
    public void ValidateCircuitBreakerOptions_With100MillisecondsBreakDuration_DoesNotThrow()
    {
        var options = new CircuitBreakerStrategyOptions
        {
            BreakDuration = TimeSpan.FromMilliseconds(100)
        };

        var act = () => ResilienceStrategyValidator.ValidateCircuitBreakerOptions(options);
        act.Should().NotThrow();
    }

    [Fact]
    public void ValidateCircuitBreakerOptions_WithBreakDurationBelow10ms_ThrowsResilienceConfigurationException()
    {
        var options = new CircuitBreakerStrategyOptions
        {
            BreakDuration = TimeSpan.FromMilliseconds(9)
        };

        var act = () => ResilienceStrategyValidator.ValidateCircuitBreakerOptions(options);
        act.Should().Throw<ResilienceConfigurationException>()
            .WithMessage("CircuitBreaker BreakDuration must be greater than or equal to 10 milliseconds.");
    }

    [Fact]
    public void ValidateCircuitBreakerOptions_WithZeroBreakDuration_ThrowsResilienceConfigurationException()
    {
        var options = new CircuitBreakerStrategyOptions
        {
            BreakDuration = TimeSpan.Zero
        };

        var act = () => ResilienceStrategyValidator.ValidateCircuitBreakerOptions(options);
        act.Should().Throw<ResilienceConfigurationException>();
    }

    [Fact]
    public void ValidateCircuitBreakerOptions_WithNegativeBreakDuration_ThrowsResilienceConfigurationException()
    {
        var options = new CircuitBreakerStrategyOptions
        {
            BreakDuration = TimeSpan.FromMilliseconds(-50)
        };

        var act = () => ResilienceStrategyValidator.ValidateCircuitBreakerOptions(options);
        act.Should().Throw<ResilienceConfigurationException>();
    }

    // PipelineBuilder Integration Tests

    [Fact]
    public void ResiliencePipelineBuilder_AddRateLimiter_ConcurrencyWithZeroWindow_BuildsSuccessfully()
    {
        var builder = new ResiliencePipelineBuilder("concurrency-zero-window");
        builder.AddRateLimiter(opt =>
        {
            opt.LimiterType = RateLimiterType.Concurrency;
            opt.PermitLimit = 10;
            opt.Window = TimeSpan.Zero;
        });

        builder.Strategies.Should().ContainSingle();
    }

    [Fact]
    public void ResiliencePipelineBuilder_AddCircuitBreaker_WithFastBreakDuration_BuildsSuccessfully()
    {
        var builder = new ResiliencePipelineBuilder("cb-fast-break");
        builder.AddCircuitBreaker(opt =>
        {
            opt.BreakDuration = TimeSpan.FromMilliseconds(10);
        });

        builder.Strategies.Should().ContainSingle();
    }
}
