// Copyright © Erickson Lopez. MIT License.
using System;
using System.Data.Common;

namespace EricksonLopez.Resilience.Classification;

/// <summary>
/// Default AOT-safe database transient classifier that inspects standard BCL <see cref="DbException"/>
/// properties (<see cref="DbException.IsTransient"/>, <see cref="DbException.SqlState"/>, and <see cref="System.Runtime.InteropServices.ExternalException.ErrorCode"/>)
/// without reflection, ensuring 100% NativeAOT trimming safety for all standard ADO.NET and EF Core providers.
/// </summary>
public sealed class DbExceptionTransientClassifier : IDatabaseTransientClassifier
{
    /// <summary>
    /// Gets the singleton instance of <see cref="DbExceptionTransientClassifier"/>.
    /// </summary>
    public static DbExceptionTransientClassifier Instance { get; } = new();

    /// <inheritdoc/>
    public bool IsTransient(Exception exception)
    {
        return IsTransientCore(exception, depth: 0);
    }

    private static bool IsTransientCore(Exception? exception, int depth)
    {
        if (exception is null || depth > 16)
        {
            return false;
        }

        if (exception is AggregateException aggEx)
        {
            foreach (var inner in aggEx.InnerExceptions)
            {
                if (IsTransientCore(inner, depth + 1))
                {
                    return true;
                }
            }

            return false;
        }

        for (var current = exception; current != null && depth <= 16; current = current.InnerException, depth++)
        {
            if (current is AggregateException innerAgg)
            {
                if (IsTransientCore(innerAgg, depth + 1))
                {
                    return true;
                }

                break;
            }

            if (current is DbException dbEx)
            {
                // 1. Standard provider-reported transient status (.NET 5+)
                if (dbEx.IsTransient)
                {
                    return true;
                }

                // 2. Standard SQLSTATE codes (.NET 7+)
                // 40P01: Postgres Deadlock
                // 40001: Serialization failure / deadlock
                // 08000, 08003, 08006: Connection dropped / unable to establish
                // 53300, 53400: Too many connections / configuration limit exceeded
                // 57P01, 57P03: Admin shutdown / cannot connect now
                if (dbEx.SqlState is "40P01" or "40001" or "08000" or "08003" or "08006" or "53300" or "53400" or "57P01" or "57P03")
                {
                    return true;
                }

                // 3. Standard error codes across major database engines when exposed via DbException.ErrorCode:
                // SQL Server: 1205 (deadlock), 3960 (snapshot conflict), 10053, 10054, 10060 (connection broken), 40613, 40197, 40501, 49918, 49919, 49920 (throttling)
                // MySQL: 1213 (deadlock), 1205 (lock wait timeout)
                if (dbEx.ErrorCode is 1205 or 1213 or 3960 or 10053 or 10054 or 10060 or 40613 or 40197 or 40501 or 49918 or 49919 or 49920)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
