// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Globalization;
using AwesomeAssertions;
using EricksonLopez.Resilience.DependencyInjection;
using FsCheck.Xunit;
using Microsoft.Extensions.Configuration;

namespace EricksonLopez.Resilience.DependencyInjection.Tests;

public sealed class PropertyBasedConfigurationInvariantsTests
{
    private static readonly CultureInfo[] TestCultures =
    {
        CultureInfo.GetCultureInfo("en-US"),
        CultureInfo.GetCultureInfo("de-DE"),
        CultureInfo.GetCultureInfo("es-ES"),
        CultureInfo.GetCultureInfo("fr-FR"),
        CultureInfo.GetCultureInfo("tr-TR")
    };

    [Property(MaxTest = 20)]
    public void Inv18_BindOptions_ProducesIdenticalOptionsAcrossDotAndCommaLocales(
        byte rawRetries,
        ushort rawDelayMs,
        byte rawRatioPercent,
        ushort rawPermitLimit,
        ushort rawTimeoutMs)
    {
        var retries = rawRetries % 10;
        var delayMs = (rawDelayMs % 5000) + 1;
        var ratio = Math.Clamp((rawRatioPercent % 100) + 1, 1, 100) / 100.0;
        var permits = (rawPermitLimit % 500) + 1;
        var timeoutMs = (rawTimeoutMs % 10000) + 10;

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Retry:MaxRetryAttempts"] = retries.ToString(CultureInfo.InvariantCulture),
                ["Retry:DelayMilliseconds"] = delayMs.ToString(CultureInfo.InvariantCulture),
                ["Retry:BackoffType"] = "ExponentialWithJitter",
                ["CB:FailureRatio"] = ratio.ToString("0.00", CultureInfo.InvariantCulture),
                ["CB:MinimumThroughput"] = "12",
                ["Timeout:TimeoutMilliseconds"] = timeoutMs.ToString(CultureInfo.InvariantCulture),
                ["RL:PermitLimit"] = permits.ToString(CultureInfo.InvariantCulture),
                ["RL:LimiterType"] = "SlidingWindow"
            })
            .Build();

        var originalCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            var baselineRetry = config.GetSection("Retry").BindRetryOptions();
            var baselineCb = config.GetSection("CB").BindCircuitBreakerOptions();
            var baselineTimeout = config.GetSection("Timeout").BindTimeoutOptions();
            var baselineRl = config.GetSection("RL").BindRateLimiterOptions();

            foreach (var culture in TestCultures)
            {
                CultureInfo.CurrentCulture = culture;

                var r = config.GetSection("Retry").BindRetryOptions();
                var cb = config.GetSection("CB").BindCircuitBreakerOptions();
                var t = config.GetSection("Timeout").BindTimeoutOptions();
                var rl = config.GetSection("RL").BindRateLimiterOptions();

                r.MaxRetryAttempts.Should().Be(baselineRetry.MaxRetryAttempts);
                r.Delay.Should().Be(baselineRetry.Delay);
                r.BackoffType.Should().Be(baselineRetry.BackoffType);
                cb.FailureRatio.Should().Be(baselineCb.FailureRatio);
                cb.MinimumThroughput.Should().Be(baselineCb.MinimumThroughput);
                t.Timeout.Should().Be(baselineTimeout.Timeout);
                rl.PermitLimit.Should().Be(baselineRl.PermitLimit);
                rl.LimiterType.Should().Be(baselineRl.LimiterType);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }
    }
}
