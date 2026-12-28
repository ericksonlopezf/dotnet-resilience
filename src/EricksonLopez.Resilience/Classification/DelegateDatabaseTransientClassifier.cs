// Copyright © Erickson Lopez. MIT License.
using System;

namespace EricksonLopez.Resilience.Classification;

/// <summary>
/// Provides an <see cref="IDatabaseTransientClassifier"/> implementation backed by a user-supplied delegate.
/// </summary>
public sealed class DelegateDatabaseTransientClassifier : IDatabaseTransientClassifier
{
    private readonly Func<Exception, bool> _predicate;

    /// <summary>
    /// Initializes a new instance of the <see cref="DelegateDatabaseTransientClassifier"/> class.
    /// </summary>
    /// <param name="predicate">The transient evaluation predicate.</param>
    /// <exception cref="ArgumentNullException"><paramref name="predicate"/> is <see langword="null"/>.</exception>
    public DelegateDatabaseTransientClassifier(Func<Exception, bool> predicate)
    {
        _predicate = predicate ?? throw new ArgumentNullException(nameof(predicate));
    }

    /// <inheritdoc/>
    public bool IsTransient(Exception exception) => _predicate(exception);
}
