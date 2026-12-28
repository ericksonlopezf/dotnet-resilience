// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Mediator;
using EricksonLopez.Resilience.AspNetCore.Http;
using EricksonLopez.Resilience.AspNetCore.Metadata;
using EricksonLopez.Resilience.Builder;
using EricksonLopez.Resilience.Classification;
using EricksonLopez.Resilience.DependencyInjection;
using EricksonLopez.Resilience.Mediator.Behaviors;
using EricksonLopez.Resilience.Mediator.Contracts;
using EricksonLopez.Resilience.OpenTelemetry;
using EricksonLopez.Resilience.Options;
using EricksonLopez.Resilience.Polly.Adapters;
using EricksonLopez.Resilience.Polly.Builders;
using EricksonLopez.Resilience.Polly.Registration;
using EricksonLopez.Resilience.Registry;
using EricksonLopez.Result;
using Microsoft.Extensions.DependencyInjection;

namespace EricksonLopez.Resilience.E2ETests.Common;

public static class E2ETestFixtures
{
    static E2ETestFixtures()
    {
        PollyResilienceRegistration.Initialize();
        PollyResilienceRegistration.RegisterTypedPipeline<string>();
        PollyResilienceRegistration.RegisterTypedPipeline<int>();
        PollyResilienceRegistration.RegisterTypedPipeline<bool>();
        PollyResilienceRegistration.RegisterTypedPipeline<Result<string>>();
    }

    public static void EnsureInitialized()
    {
        // Triggers static ctor
    }

    public sealed record ResilientTestCommand(string Payload) : IResilientRequest, ICommand<Result<string>>
    {
        public string ResiliencePolicy => "e2e-command-policy";
    }

    public sealed record ResilientTestQuery(Guid Id) : IResilientRequest, IQuery<Result<int>>
    {
        public string ResiliencePolicy => "e2e-query-policy";
    }

    public readonly struct TestNext<T> : INext<T>
    {
        private readonly Func<ValueTask<T>> _callback;

        public TestNext(Func<ValueTask<T>> callback)
        {
            _callback = callback;
        }

        public ValueTask<T> InvokeAsync() => _callback();
    }

    public sealed class MockFlakyHttpMessageHandler : HttpMessageHandler
    {
        private int _attempts;
        private readonly int _failTimes;
        private readonly HttpStatusCode _failureCode;
        private readonly string _successPayload;

        public int Attempts => _attempts;

        public MockFlakyHttpMessageHandler(int failTimes = 2, HttpStatusCode failureCode = HttpStatusCode.ServiceUnavailable, string successPayload = "{\"ok\":true}")
        {
            _failTimes = failTimes;
            _failureCode = failureCode;
            _successPayload = successPayload;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            int current = Interlocked.Increment(ref _attempts);
            if (current <= _failTimes)
            {
                throw new HttpRequestException($"Service error on attempt {current}", null, _failureCode);
            }

            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(_successPayload)
            };
            return Task.FromResult(response);
        }
    }

    public sealed class MockDeadlockSqlException : Exception
    {
        public int Number { get; }

        public MockDeadlockSqlException(int number = 1205) : base($"SQL Deadlock (error {number})")
        {
            Number = number;
        }
    }

    public static bool TryGetAmbientScopeToken(out CancellationToken token)
    {
        token = CancellationToken.None;
        var abstractionsAsm = typeof(IResilienceExecutor).Assembly;
        var scopeType = abstractionsAsm.GetType("EricksonLopez.Resilience.ResilienceExecutionContextScope");
        if (scopeType == null)
            return false;

        var prop = scopeType.GetProperty("CurrentToken", BindingFlags.Public | BindingFlags.Static);
        if (prop == null)
            return false;

        token = (CancellationToken)prop.GetValue(null)!;
        return true;
    }

    public static IDisposable? TrySetAmbientScopeToken(CancellationToken token)
    {
        var abstractionsAsm = typeof(IResilienceExecutor).Assembly;
        var scopeType = abstractionsAsm.GetType("EricksonLopez.Resilience.ResilienceExecutionContextScope");
        if (scopeType == null)
            return null;

        var method = scopeType.GetMethod("SetCurrentToken", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        if (method == null)
            return null;

        var result = method.Invoke(null, [token]);
        return result as IDisposable;
    }

    public static bool IsDatabaseClassifierContractAvailable()
    {
        var abstractionsAsm = typeof(IResilienceExecutor).Assembly;
        return abstractionsAsm.GetType("EricksonLopez.Resilience.IDatabaseTransientClassifier") != null ||
               abstractionsAsm.GetType("EricksonLopez.Resilience.Classification.IDatabaseTransientClassifier") != null;
    }
}
