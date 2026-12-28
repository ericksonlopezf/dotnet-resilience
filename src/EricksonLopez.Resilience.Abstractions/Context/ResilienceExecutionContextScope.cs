// Copyright © Erickson Lopez. MIT License.
using System;
using System.Threading;

namespace EricksonLopez.Resilience;

/// <summary>
/// Provides an ambient execution context scope that bridges <see cref="CancellationToken"/> instances
/// across asynchronous execution boundaries where interface signatures cannot directly pass a cancellation token.
/// </summary>
/// <remarks>
/// Under high-concurrency pipeline execution, strategies such as timeouts or hedge deadlines cancel tokens
/// deep within inner scopes. This ambient bridge enables downstream handlers, database interceptors, and
/// pipeline behaviors to observe token cancellation without altering existing zero-allocation parameterless signatures.
/// </remarks>
public static class ResilienceExecutionContextScope
{
    private static readonly AsyncLocal<CancellationToken> _ambientToken = new();

    /// <summary>
    /// Gets the ambient <see cref="CancellationToken"/> associated with the current asynchronous execution context.
    /// If no scope is active, returns <see cref="CancellationToken.None"/>.
    /// </summary>
    public static CancellationToken CurrentToken => _ambientToken.Value;

    /// <summary>
    /// Gets a value indicating whether an ambient cancellation token is active and capable of being canceled.
    /// </summary>
    public static bool HasCurrentToken => _ambientToken.Value.CanBeCanceled;

    /// <summary>
    /// Sets the ambient cancellation token for the current asynchronous execution context.
    /// </summary>
    /// <param name="token">The cancellation token to set as ambient.</param>
    /// <returns>
    /// A zero-allocation <see cref="TokenScope"/> struct that restores the previous ambient token upon disposal.
    /// </returns>
    public static TokenScope SetCurrentToken(CancellationToken token)
    {
        var previous = _ambientToken.Value;
        if (previous == token)
        {
            return default;
        }

        _ambientToken.Value = token;
        return new TokenScope(previous);
    }

    /// <summary>
    /// Gets the current ambient <see cref="CancellationToken"/> if one is active and can be canceled;
    /// otherwise returns the specified <paramref name="fallback"/> token.
    /// </summary>
    /// <param name="fallback">The fallback token to return if no ambient token is active.</param>
    /// <returns>The active ambient token or <paramref name="fallback"/>.</returns>
    public static CancellationToken GetCurrentOrDefault(CancellationToken fallback = default)
    {
        var current = _ambientToken.Value;
        return current.CanBeCanceled ? current : fallback;
    }

    /// <summary>
    /// Manages the lifetime of an ambient cancellation token scope as a lightweight stack-allocated struct.
    /// Restores the previous ambient token when disposed without allocating heap memory.
    /// </summary>
    /// <remarks>
    /// A <see langword="default"/> instance of <see cref="TokenScope"/> represents a no-op scope whose
    /// <see cref="Dispose"/> method completes without modifying the ambient cancellation token.
    /// </remarks>
    public readonly struct TokenScope : IDisposable, IEquatable<TokenScope>
    {
        private readonly CancellationToken _previous;
        private readonly bool _initialized;

        internal TokenScope(CancellationToken previous)
        {
            _previous = previous;
            _initialized = true;
        }

        /// <summary>
        /// Restores the previous ambient <see cref="CancellationToken"/> associated with this execution context.
        /// </summary>
        /// <remarks>
        /// Calling this method on a <see langword="default"/> instance is a safe no-op.
        /// </remarks>
        public void Dispose()
        {
            if (_initialized)
            {
                _ambientToken.Value = _previous;
            }
        }

        /// <inheritdoc/>
        public bool Equals(TokenScope other) =>
            _previous.Equals(other._previous) && _initialized == other._initialized;

        /// <inheritdoc/>
        public override bool Equals(object? obj) =>
            obj is TokenScope other && Equals(other);

        /// <inheritdoc/>
        public override int GetHashCode() =>
            HashCode.Combine(_previous, _initialized);

        /// <summary>
        /// Determines whether two <see cref="TokenScope"/> instances are equal.
        /// </summary>
        /// <param name="left">The first <see cref="TokenScope"/> to compare.</param>
        /// <param name="right">The second <see cref="TokenScope"/> to compare.</param>
        /// <returns><see langword="true"/> if <paramref name="left"/> and <paramref name="right"/> are equal; otherwise, <see langword="false"/>.</returns>
        public static bool operator ==(TokenScope left, TokenScope right) => left.Equals(right);

        /// <summary>
        /// Determines whether two <see cref="TokenScope"/> instances are not equal.
        /// </summary>
        /// <param name="left">The first <see cref="TokenScope"/> to compare.</param>
        /// <param name="right">The second <see cref="TokenScope"/> to compare.</param>
        /// <returns><see langword="true"/> if <paramref name="left"/> and <paramref name="right"/> are not equal; otherwise, <see langword="false"/>.</returns>
        public static bool operator !=(TokenScope left, TokenScope right) => !left.Equals(right);
    }
}
