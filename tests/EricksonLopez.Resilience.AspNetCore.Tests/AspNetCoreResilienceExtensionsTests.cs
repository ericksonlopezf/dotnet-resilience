// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Resilience.AspNetCore.Extensions;
using EricksonLopez.Resilience.AspNetCore.Filters;
using EricksonLopez.Resilience.AspNetCore.Metadata;
using EricksonLopez.Resilience.AspNetCore.Middleware;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EricksonLopez.Resilience.AspNetCore.Tests;

public sealed class AspNetCoreResilienceExtensionsTests
{
    private sealed class MockEndpointConventionBuilder : IEndpointConventionBuilder
    {
        public List<object> Metadata { get; } = new();

        public void Add(Action<EndpointBuilder> convention)
        {
            var builder = new TestEndpointBuilder();
            convention(builder);
            Metadata.AddRange(builder.Metadata);
        }

        private sealed class TestEndpointBuilder : EndpointBuilder
        {
            public override Endpoint Build() => throw new NotImplementedException();
        }
    }

    #region ResilienceEndpointMetadata

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ResilienceEndpointMetadata_NullOrWhitespace_ThrowsArgumentException(string? policyName)
    {
        Action act = () => _ = new ResilienceEndpointMetadata(policyName!);
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void ResilienceEndpointMetadata_ValidPolicyName_SetsProperty()
    {
        var metadata = new ResilienceEndpointMetadata("order-policy");
        metadata.PolicyName.Should().Be("order-policy");
    }

    #endregion

    #region AspNetCoreResilienceExtensions

    [Fact]
    public void RequireResilience_NullBuilder_ThrowsArgumentNullException()
    {
        IEndpointConventionBuilder? builder = null;
        Action act = () => builder!.RequireResilience("test-policy");
        act.Should().Throw<ArgumentNullException>();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void RequireResilience_NullOrWhitespacePolicyName_ThrowsArgumentException(string? policyName)
    {
        var builder = new MockEndpointConventionBuilder();
        Action act = () => builder.RequireResilience(policyName!);
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void RequireResilience_AttachesResilienceEndpointMetadata_AndReturnsSameBuilder()
    {
        // Arrange
        var builder = new MockEndpointConventionBuilder();

        // Act
        var returned = builder.RequireResilience("weather-policy");

        // Assert
        returned.Should().BeSameAs(builder);
        builder.Metadata.Should().ContainSingle()
            .Which.Should().BeOfType<ResilienceEndpointMetadata>()
            .Which.PolicyName.Should().Be("weather-policy");
    }

    #endregion

    #region ResilienceEndpointFilter Tests

    [Fact]
    public async Task ResilienceEndpointFilter_WithoutMetadata_PassesThroughDirectly()
    {
        var filter = new ResilienceEndpointFilter();
        var httpContext = new DefaultHttpContext();
        var invocationContext = new TestEndpointFilterInvocationContext(httpContext);

        bool nextInvoked = false;
        EndpointFilterDelegate next = ctx =>
        {
            nextInvoked = true;
            return ValueTask.FromResult<object?>("PassedDirectly");
        };

        var result = await filter.InvokeAsync(invocationContext, next);

        nextInvoked.Should().BeTrue();
        result.Should().Be("PassedDirectly");
    }

    [Fact]
    public async Task ResilienceEndpointFilter_WithMetadata_ExecutesThroughExecutor()
    {
        var executor = new MockResilienceExecutor();
        var services = new ServiceCollection();
        services.AddSingleton<IResilienceExecutor>(executor);
        var serviceProvider = services.BuildServiceProvider();

        var httpContext = new DefaultHttpContext { RequestServices = serviceProvider };
        var endpoint = new Endpoint(
            _ => Task.CompletedTask,
            new EndpointMetadataCollection(new ResilienceEndpointMetadata("orders-policy")),
            "TestEndpoint");
        httpContext.SetEndpoint(endpoint);

        var filter = new ResilienceEndpointFilter();
        var invocationContext = new TestEndpointFilterInvocationContext(httpContext);

        bool nextInvoked = false;
        EndpointFilterDelegate next = ctx =>
        {
            nextInvoked = true;
            return ValueTask.FromResult<object?>("FilterExecuted");
        };

        var result = await filter.InvokeAsync(invocationContext, next);

        nextInvoked.Should().BeTrue();
        result.Should().Be("FilterExecuted");
        executor.ExecuteCalls.Should().Be(1);
        executor.LastPolicyName.Should().Be("orders-policy");
    }

    [Fact]
    public async Task ResilienceEndpointFilter_WhenReentered_ExecutesOnlyOnce()
    {
        var executor = new MockResilienceExecutor();
        var services = new ServiceCollection();
        services.AddSingleton<IResilienceExecutor>(executor);
        var serviceProvider = services.BuildServiceProvider();

        var httpContext = new DefaultHttpContext { RequestServices = serviceProvider };
        var endpoint = new Endpoint(
            _ => Task.CompletedTask,
            new EndpointMetadataCollection(new ResilienceEndpointMetadata("reentrant-policy")),
            "TestEndpoint");
        httpContext.SetEndpoint(endpoint);

        // Simulate reentrancy by setting the key beforehand
        httpContext.Items[ResilienceEndpointFilter.ReentrancyKeyPrefix + "reentrant-policy"] = true;

        var filter = new ResilienceEndpointFilter();
        var invocationContext = new TestEndpointFilterInvocationContext(httpContext);

        bool nextInvoked = false;
        EndpointFilterDelegate next = ctx =>
        {
            nextInvoked = true;
            return ValueTask.FromResult<object?>("BypassedReentrant");
        };

        var result = await filter.InvokeAsync(invocationContext, next);

        nextInvoked.Should().BeTrue();
        result.Should().Be("BypassedReentrant");
        executor.ExecuteCalls.Should().Be(0); // Bypassed executor due to reentrancy protection
    }

    #endregion

    #region ResilienceMiddleware Tests

    [Fact]
    public async Task ResilienceMiddleware_WithoutMetadata_PassesThroughDirectly()
    {
        var executor = new MockResilienceExecutor();
        bool nextInvoked = false;
        RequestDelegate next = ctx =>
        {
            nextInvoked = true;
            return Task.CompletedTask;
        };

        var middleware = new ResilienceMiddleware(next);
        var httpContext = new DefaultHttpContext();

        await middleware.InvokeAsync(httpContext, executor);

        nextInvoked.Should().BeTrue();
        executor.ExecuteCalls.Should().Be(0);
    }

    [Fact]
    public async Task ResilienceMiddleware_WithMetadata_ExecutesThroughExecutor()
    {
        var executor = new MockResilienceExecutor();
        bool nextInvoked = false;
        RequestDelegate next = ctx =>
        {
            nextInvoked = true;
            return Task.CompletedTask;
        };

        var middleware = new ResilienceMiddleware(next);
        var httpContext = new DefaultHttpContext();
        var endpoint = new Endpoint(
            _ => Task.CompletedTask,
            new EndpointMetadataCollection(new ResilienceEndpointMetadata("middleware-policy")),
            "TestEndpoint");
        httpContext.SetEndpoint(endpoint);

        await middleware.InvokeAsync(httpContext, executor);

        nextInvoked.Should().BeTrue();
        executor.ExecuteCalls.Should().Be(1);
        executor.LastPolicyName.Should().Be("middleware-policy");
    }

    [Fact]
    public async Task ResilienceMiddleware_WhenReentered_ExecutesOnlyOnce()
    {
        var executor = new MockResilienceExecutor();
        bool nextInvoked = false;
        RequestDelegate next = ctx =>
        {
            nextInvoked = true;
            return Task.CompletedTask;
        };

        var middleware = new ResilienceMiddleware(next);
        var httpContext = new DefaultHttpContext();
        var endpoint = new Endpoint(
            _ => Task.CompletedTask,
            new EndpointMetadataCollection(new ResilienceEndpointMetadata("reentrant-mid-policy")),
            "TestEndpoint");
        httpContext.SetEndpoint(endpoint);

        httpContext.Items[ResilienceEndpointFilter.ReentrancyKeyPrefix + "reentrant-mid-policy"] = true;

        await middleware.InvokeAsync(httpContext, executor);

        nextInvoked.Should().BeTrue();
        executor.ExecuteCalls.Should().Be(0);
    }

    [Fact]
    public void UseResilience_NullApp_ThrowsArgumentNullException()
    {
        IApplicationBuilder? app = null;
        Action act = () => app!.UseResilience();
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void UseResilience_ValidApp_RegistersMiddleware()
    {
        var services = new ServiceCollection();
        var sp = services.BuildServiceProvider();
        var app = new ApplicationBuilder(sp);

        var returned = app.UseResilience();
        returned.Should().BeSameAs(app);
    }

    #endregion

    private sealed class TestEndpointFilterInvocationContext : EndpointFilterInvocationContext
    {
        private readonly HttpContext _httpContext;
        private readonly IList<object?> _arguments;

        public TestEndpointFilterInvocationContext(HttpContext httpContext, IList<object?>? arguments = null)
        {
            _httpContext = httpContext;
            _arguments = arguments ?? Array.Empty<object?>();
        }

        public override HttpContext HttpContext => _httpContext;
        public override IList<object?> Arguments => _arguments;
        public override T GetArgument<T>(int index) => (T)Arguments[index]!;
    }

    private sealed class MockResilienceExecutor : IResilienceExecutor
    {
        public int ExecuteCalls { get; private set; }
        public string? LastPolicyName { get; private set; }

        public ValueTask<TResult> ExecuteAsync<TResult>(
            string policyName,
            Func<ResilienceContext, ValueTask<TResult>> operation,
            ResilienceContext context,
            CancellationToken cancellationToken = default)
        {
            ExecuteCalls++;
            LastPolicyName = policyName;
            return operation(context);
        }

        public ValueTask<TResult> ExecuteAsync<TResult>(
            string policyName,
            Func<CancellationToken, ValueTask<TResult>> operation,
            CancellationToken cancellationToken = default)
        {
            ExecuteCalls++;
            LastPolicyName = policyName;
            return operation(cancellationToken);
        }

        public ValueTask ExecuteAsync(
            string policyName,
            Func<ResilienceContext, ValueTask> operation,
            ResilienceContext context,
            CancellationToken cancellationToken = default)
        {
            ExecuteCalls++;
            LastPolicyName = policyName;
            return operation(context);
        }

        public ValueTask ExecuteAsync(
            string policyName,
            Func<CancellationToken, ValueTask> operation,
            CancellationToken cancellationToken = default)
        {
            ExecuteCalls++;
            LastPolicyName = policyName;
            return operation(cancellationToken);
        }
    }
}
