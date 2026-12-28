// Copyright © Erickson Lopez. MIT License.
using System;

namespace EricksonLopez.Resilience.Classification;

/// <summary>
/// Defines a contract for evaluating database exceptions to determine if they represent transient failures
/// (such as SQL Server deadlock 1205, PostgreSQL deadlock 40P01, or MySQL deadlock 1213) in an AOT-safe manner.
/// </summary>
public interface IDatabaseTransientClassifier
{
    /// <summary>
    /// Determines whether the specified exception represents a transient database error eligible for retry.
    /// </summary>
    /// <param name="exception">The database exception to evaluate.</param>
    /// <returns><see langword="true"/> if the exception represents a transient database error; otherwise, <see langword="false"/>.</returns>
    bool IsTransient(Exception exception);
}
