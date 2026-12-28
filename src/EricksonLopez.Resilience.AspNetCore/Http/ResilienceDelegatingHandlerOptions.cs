// Copyright © Erickson Lopez. MIT License.
using System;

namespace EricksonLopez.Resilience.AspNetCore.Http;

/// <summary>
/// Configures behavior and resource limits for <see cref="ResilienceDelegatingHandler"/>.
/// </summary>
public sealed class ResilienceDelegatingHandlerOptions
{
    /// <summary>
    /// Represents the default maximum request content buffer size in bytes (10 MB, or 10,485,760 bytes).
    /// </summary>
    public const long DefaultMaxBufferSize = 10 * 1024 * 1024;

    private long _maxBufferSize = DefaultMaxBufferSize;

    /// <summary>
    /// Gets or sets the maximum request content buffer size in bytes for retryable requests.
    /// </summary>
    /// <value>
    /// A non-negative 64-bit integer specifying the buffer limit in bytes. The default value is <see cref="DefaultMaxBufferSize"/> (<c>10,485,760</c> bytes).
    /// </value>
    /// <exception cref="ArgumentOutOfRangeException">The assigned value is negative.</exception>
    public long MaxBufferSize
    {
        get => _maxBufferSize;
        set
        {
            if (value < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), "MaxBufferSize must be non-negative.");
            }
            _maxBufferSize = value;
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether request content buffering is enabled to support retries.
    /// </summary>
    /// <value>
    /// <see langword="true"/> to buffer request content into memory before execution; <see langword="false"/> to stream without buffering. The default value is <see langword="true"/>.
    /// </value>
    public bool BufferRequestContent { get; set; } = true;
}
