// Copyright © Erickson Lopez. MIT License.
using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Resilience.AspNetCore.Http;
using EricksonLopez.Resilience.AspNetCore.Metadata;
using EricksonLopez.Resilience.Builder;
using EricksonLopez.Resilience.E2ETests.Common;
using EricksonLopez.Resilience.Options;
using EricksonLopez.Resilience.Polly.Adapters;
using EricksonLopez.Resilience.Registry;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace EricksonLopez.Resilience.E2ETests.Tier2_BoundaryAndCornerCases;

[Trait("Category", "Tier2")]
public sealed class Tier2_AspNetCoreEdgeCasesTests
{
    public Tier2_AspNetCoreEdgeCasesTests()
    {
        E2ETestFixtures.EnsureInitialized();
    }

    #region F05: AspNetCore Resilience Enforcement Edge Cases (5 tests)

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void F05_T2_01_ResilienceEndpointMetadata_NullOrWhitespacePolicyName_ThrowsArgumentException(string? policyName)
    {
        Action act = () => _ = new ResilienceEndpointMetadata(policyName!);
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void F05_T2_02_EndpointMetadataCollection_Empty_ReturnsNullMetadata()
    {
        var collection = new EndpointMetadataCollection();
        collection.GetMetadata<ResilienceEndpointMetadata>().Should().BeNull();
    }

    [Fact]
    public void F05_T2_03_EndpointMetadataCollection_MultipleMetadata_ReturnsFirstMatching()
    {
        var m1 = new ResilienceEndpointMetadata("p1");
        var m2 = new ResilienceEndpointMetadata("p2");
        var collection = new EndpointMetadataCollection(m1, m2);

        var ordered = collection.GetOrderedMetadata<ResilienceEndpointMetadata>();
        ordered[0].Should().BeSameAs(m1);
        collection.GetMetadata<ResilienceEndpointMetadata>().Should().BeSameAs(m2);
    }

    [Fact]
    public void F05_T2_04_ResilienceEndpointMetadata_ExtremePolicyNameLength_IsPreserved()
    {
        string longName = new string('a', 500);
        var metadata = new ResilienceEndpointMetadata(longName);
        metadata.PolicyName.Should().Be(longName);
    }

    [Fact]
    public void F05_T2_05_ResilienceEndpointMetadata_SpecialCharactersInPolicyName_IsPreserved()
    {
        string specialName = "policy:v1/sub-policy#tenant_123.alpha";
        var metadata = new ResilienceEndpointMetadata(specialName);
        metadata.PolicyName.Should().Be(specialName);
    }

    #endregion

    #region F06: HTTP Streaming Buffer DoS Protection Edge Cases (5 tests)

    [Fact]
    public void F06_T2_01_ResilienceDelegatingHandler_WhitespacePolicyName_ThrowsArgumentException()
    {
        var registry = new ResiliencePipelineRegistry();
        var executor = new PollyResilienceExecutor(registry);

        Action act = () => _ = new ResilienceDelegatingHandler(executor, "   ");
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public async Task F06_T2_02_ResilienceDelegatingHandler_NullContent_DoesNotAttemptBuffering()
    {
        var registry = new ResiliencePipelineRegistry();
        var b = new ResiliencePipelineBuilder("http-null-content");
        registry.Register("http-null-content", b.Build());

        var executor = new PollyResilienceExecutor(registry);
        var inner = new E2ETestFixtures.MockFlakyHttpMessageHandler(failTimes: 0);
        var handler = new ResilienceDelegatingHandler(executor, "http-null-content")
        {
            InnerHandler = inner
        };

        using var client = new HttpClient(handler);
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.example.com/nocontent")
        {
            Content = null
        };

        var response = await client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task F06_T2_03_ResilienceDelegatingHandler_StreamContent_ReplayableOnRetry()
    {
        var registry = new ResiliencePipelineRegistry();
        var b = new ResiliencePipelineBuilder("http-stream-retry");
        b.AddRetry(new RetryStrategyOptions
        {
            MaxRetryAttempts = 2,
            Delay = TimeSpan.FromMilliseconds(5),
            ShouldHandleException = ex => ex is HttpRequestException
        });
        registry.Register("http-stream-retry", b.Build());

        var executor = new PollyResilienceExecutor(registry);
        var inner = new E2ETestFixtures.MockFlakyHttpMessageHandler(failTimes: 1);
        var handler = new ResilienceDelegatingHandler(executor, "http-stream-retry")
        {
            InnerHandler = inner
        };

        using var client = new HttpClient(handler);
        var memoryStream = new MemoryStream("streamed-payload-bytes"u8.ToArray());
        using var streamContent = new StreamContent(memoryStream);

        var response = await client.PostAsync("https://api.example.com/stream", streamContent);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        inner.Attempts.Should().Be(2);
    }

    [Fact]
    public async Task F06_T2_04_ResilienceDelegatingHandler_EmptyContent_BuffersSuccessfully()
    {
        var registry = new ResiliencePipelineRegistry();
        var b = new ResiliencePipelineBuilder("http-empty-content");
        registry.Register("http-empty-content", b.Build());

        var executor = new PollyResilienceExecutor(registry);
        var inner = new E2ETestFixtures.MockFlakyHttpMessageHandler(failTimes: 0);
        var handler = new ResilienceDelegatingHandler(executor, "http-empty-content")
        {
            InnerHandler = inner
        };

        using var client = new HttpClient(handler);
        using var emptyContent = new ByteArrayContent(Array.Empty<byte>());

        var response = await client.PostAsync("https://api.example.com/empty", emptyContent);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task F06_T2_05_ResilienceDelegatingHandler_PreCanceledToken_AbortsWithoutHttpCall()
    {
        var registry = new ResiliencePipelineRegistry();
        var b = new ResiliencePipelineBuilder("http-pre-cancel");
        registry.Register("http-pre-cancel", b.Build());

        var executor = new PollyResilienceExecutor(registry);
        var inner = new E2ETestFixtures.MockFlakyHttpMessageHandler(failTimes: 0);
        var handler = new ResilienceDelegatingHandler(executor, "http-pre-cancel")
        {
            InnerHandler = inner
        };

        using var client = new HttpClient(handler);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Func<Task> act = async () =>
        {
            await client.GetAsync("https://api.example.com/cancel", cts.Token);
        };

        await act.Should().ThrowAsync<OperationCanceledException>();
        inner.Attempts.Should().Be(0);
    }

    #endregion
}
