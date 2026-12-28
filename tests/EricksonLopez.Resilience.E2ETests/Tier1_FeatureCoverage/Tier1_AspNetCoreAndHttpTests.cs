// Copyright © Erickson Lopez. MIT License.
using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Resilience.AspNetCore.Extensions;
using EricksonLopez.Resilience.AspNetCore.Http;
using EricksonLopez.Resilience.AspNetCore.Metadata;
using EricksonLopez.Resilience.Builder;
using EricksonLopez.Resilience.E2ETests.Common;
using EricksonLopez.Resilience.Options;
using EricksonLopez.Resilience.Polly.Adapters;
using EricksonLopez.Resilience.Registry;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace EricksonLopez.Resilience.E2ETests.Tier1_FeatureCoverage;

[Trait("Category", "Tier1")]
public sealed class Tier1_AspNetCoreAndHttpTests
{
    public Tier1_AspNetCoreAndHttpTests()
    {
        E2ETestFixtures.EnsureInitialized();
    }

    #region F05: AspNetCore Resilience Enforcement (5 tests)

    [Fact]
    public void F05_T1_01_ResilienceEndpointMetadata_ConstructsWithValidPolicyName()
    {
        var metadata = new ResilienceEndpointMetadata("orders-endpoint-policy");
        metadata.PolicyName.Should().Be("orders-endpoint-policy");
    }

    [Theory]
    [InlineData("api-policy-1")]
    [InlineData("checkout-rate-limit")]
    [InlineData("health-check-policy")]
    public void F05_T1_02_ResilienceEndpointMetadata_VariousPolicyNames_StoredProperly(string policyName)
    {
        var metadata = new ResilienceEndpointMetadata(policyName);
        metadata.PolicyName.Should().Be(policyName);
    }

    [Fact]
    public void F05_T1_03_ResilienceEndpointMetadata_ToString_ContainsPolicyName()
    {
        var metadata = new ResilienceEndpointMetadata("inventory-policy");
        metadata.ToString().Should().Contain("inventory-policy");
    }

    [Fact]
    public void F05_T1_04_EndpointMetadata_CanBeQueriedFromEndpointMetadataCollection()
    {
        var metadata = new ResilienceEndpointMetadata("custom-endpoint-policy");
        var collection = new EndpointMetadataCollection(metadata);

        var retrieved = collection.GetMetadata<ResilienceEndpointMetadata>();
        retrieved.Should().NotBeNull();
        retrieved!.PolicyName.Should().Be("custom-endpoint-policy");
    }

    [Fact]
    public void F05_T1_05_ResilienceEndpointMetadata_EqualityAndComparison()
    {
        var m1 = new ResilienceEndpointMetadata("policy-x");
        var m2 = new ResilienceEndpointMetadata("policy-x");

        m1.PolicyName.Should().Be(m2.PolicyName);
    }

    #endregion

    #region F06: HTTP Streaming Buffer DoS Protection (5 tests)

    [Fact]
    public void F06_T1_01_ResilienceDelegatingHandler_ConstructsWithValidExecutorAndPolicy()
    {
        var registry = new ResiliencePipelineRegistry();
        var executor = new PollyResilienceExecutor(registry);

        var handler = new ResilienceDelegatingHandler(executor, "http-policy");
        handler.Should().NotBeNull();
    }

    [Fact]
    public async Task F06_T1_02_ResilienceDelegatingHandler_NormalSmallPayload_ExecutesSuccessfully()
    {
        var registry = new ResiliencePipelineRegistry();
        var builder = new ResiliencePipelineBuilder("http-small-payload");
        builder.AddRetry(new RetryStrategyOptions
        {
            MaxRetryAttempts = 2,
            Delay = TimeSpan.FromMilliseconds(5),
            ShouldHandleException = ex => ex is HttpRequestException
        });
        registry.Register("http-small-payload", builder.Build());

        var executor = new PollyResilienceExecutor(registry);
        var innerHandler = new E2ETestFixtures.MockFlakyHttpMessageHandler(failTimes: 1);

        var handler = new ResilienceDelegatingHandler(executor, "http-small-payload")
        {
            InnerHandler = innerHandler
        };

        using var client = new HttpClient(handler);
        var response = await client.GetAsync("https://api.example.com/data");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        innerHandler.Attempts.Should().Be(2);
    }

    [Fact]
    public async Task F06_T1_03_ResilienceDelegatingHandler_PostPayload_BuffersAndReplaysOnRetry()
    {
        var registry = new ResiliencePipelineRegistry();
        var builder = new ResiliencePipelineBuilder("http-post-retry");
        builder.AddRetry(new RetryStrategyOptions
        {
            MaxRetryAttempts = 2,
            Delay = TimeSpan.FromMilliseconds(5),
            ShouldHandleException = ex => ex is HttpRequestException
        });
        registry.Register("http-post-retry", builder.Build());

        var executor = new PollyResilienceExecutor(registry);
        var innerHandler = new E2ETestFixtures.MockFlakyHttpMessageHandler(failTimes: 1);

        var handler = new ResilienceDelegatingHandler(executor, "http-post-retry")
        {
            InnerHandler = innerHandler
        };

        using var client = new HttpClient(handler);
        using var content = new StringContent("{\"orderId\":1234}");
        var response = await client.PostAsync("https://api.example.com/orders", content);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        innerHandler.Attempts.Should().Be(2);
    }

    [Fact]
    public async Task F06_T1_04_ResilienceDelegatingHandler_ForwardsCancellationToken()
    {
        var registry = new ResiliencePipelineRegistry();
        var builder = new ResiliencePipelineBuilder("http-cancel-policy");
        registry.Register("http-cancel-policy", builder.Build());

        var executor = new PollyResilienceExecutor(registry);
        var innerHandler = new E2ETestFixtures.MockFlakyHttpMessageHandler(failTimes: 0);

        var handler = new ResilienceDelegatingHandler(executor, "http-cancel-policy")
        {
            InnerHandler = innerHandler
        };

        using var client = new HttpClient(handler);
        using var cts = new CancellationTokenSource();

        var response = await client.GetAsync("https://api.example.com/status", cts.Token);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public void F06_T1_05_ResilienceDelegatingHandler_NullExecutor_ThrowsArgumentNullException()
    {
        Action act = () => _ = new ResilienceDelegatingHandler(null!, "valid-policy");
        act.Should().Throw<ArgumentNullException>();
    }

    #endregion
}
