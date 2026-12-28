// Copyright © Erickson Lopez. MIT License.
using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace EricksonLopez.Resilience.AspNetCore.Http;

/// <summary>
/// Represents a <see cref="DelegatingHandler"/> that executes outgoing HTTP requests within a named <see cref="IResilienceExecutor"/> policy.
/// </summary>
public sealed class ResilienceDelegatingHandler : DelegatingHandler
{
    private readonly IResilienceExecutor _executor;
    private readonly string _policyName;
    private readonly ResilienceDelegatingHandlerOptions _options;

    /// <summary>
    /// Initializes a new instance of the <see cref="ResilienceDelegatingHandler"/> class.
    /// </summary>
    /// <param name="executor">The resilience executor.</param>
    /// <param name="policyName">The name of the resilience policy to apply.</param>
    /// <param name="options">Optional handler configuration options.</param>
    /// <exception cref="ArgumentNullException"><paramref name="executor"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="policyName"/> is <see langword="null"/> or whitespace.</exception>
    public ResilienceDelegatingHandler(
        IResilienceExecutor executor,
        string policyName,
        ResilienceDelegatingHandlerOptions? options = null)
    {
        _executor = executor ?? throw new ArgumentNullException(nameof(executor));
        ArgumentException.ThrowIfNullOrWhiteSpace(policyName);
        _policyName = policyName;
        _options = options ?? new ResilienceDelegatingHandlerOptions();
    }

    /// <summary>
    /// Gets the handler options.
    /// </summary>
    public ResilienceDelegatingHandlerOptions Options => _options;

    /// <summary>
    /// Sends an HTTP request through the configured <see cref="IResilienceExecutor"/> policy, optionally buffering request content for retries.
    /// </summary>
    /// <param name="request">The outgoing HTTP request message.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests during the asynchronous operation.</param>
    /// <returns>A <see cref="Task{TResult}"/> representing the asynchronous operation. The task result contains the final <see cref="HttpResponseMessage"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    /// <exception cref="InvalidOperationException">Request content exceeds <see cref="ResilienceDelegatingHandlerOptions.MaxBufferSize"/> when buffering is enabled.</exception>
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        if (_options.BufferRequestContent && request.Content != null)
        {
            if (request.Content.Headers.ContentLength.HasValue &&
                request.Content.Headers.ContentLength.Value > _options.MaxBufferSize)
            {
                throw new InvalidOperationException(
                    $"Request content length ({request.Content.Headers.ContentLength.Value} bytes) exceeds the configured maximum buffer limit of {_options.MaxBufferSize} bytes. " +
                    "Increase ResilienceDelegatingHandlerOptions.MaxBufferSize or disable request buffering for streaming endpoints.");
            }

            try
            {
                await request.Content.LoadIntoBufferAsync(_options.MaxBufferSize, cancellationToken).ConfigureAwait(false);
            }
            catch (HttpRequestException ex) when (ex.InnerException is ArgumentOutOfRangeException ||
                                                  (ex.Message != null && ex.Message.Contains("buffer", StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException(
                    $"Request content exceeds the configured maximum buffer limit of {_options.MaxBufferSize} bytes. " +
                    "Increase ResilienceDelegatingHandlerOptions.MaxBufferSize or disable request buffering for streaming endpoints.", ex);
            }
            catch (ArgumentOutOfRangeException ex)
            {
                throw new InvalidOperationException(
                    $"Request content exceeds the configured maximum buffer limit of {_options.MaxBufferSize} bytes. " +
                    "Increase ResilienceDelegatingHandlerOptions.MaxBufferSize or disable request buffering for streaming endpoints.", ex);
            }
        }

        var context = new ResilienceContext(
            _policyName,
            operationName: $"HTTP {request.Method} {request.RequestUri?.Host}",
            cancellationToken: cancellationToken);

        HttpResponseMessage? lastAttemptResponse = null;
        try
        {
            var result = await _executor.ExecuteAsync(
                _policyName,
                async ctx =>
                {
                    // Dispose any intermediate transient HttpResponseMessage discarded by a prior retry attempt
                    // before issuing the next network call so underlying sockets and streams are never leaked.
                    if (lastAttemptResponse != null)
                    {
                        lastAttemptResponse.Dispose();
                        lastAttemptResponse = null;
                    }

                    using var scope = ResilienceExecutionContextScope.SetCurrentToken(ctx.CancellationToken);
                    var response = await base.SendAsync(request, ctx.CancellationToken).ConfigureAwait(false);
                    lastAttemptResponse = response;
                    return response;
                },
                context,
                cancellationToken).ConfigureAwait(false);

            if (lastAttemptResponse != null && !ReferenceEquals(lastAttemptResponse, result))
            {
                lastAttemptResponse.Dispose();
            }

            return result;
        }
        catch
        {
            lastAttemptResponse?.Dispose();
            throw;
        }
    }
}
