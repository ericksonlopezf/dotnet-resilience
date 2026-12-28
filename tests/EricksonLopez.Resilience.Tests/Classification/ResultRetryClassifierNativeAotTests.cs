// Copyright © Erickson Lopez. MIT License.
using System;
using System.IO;
using AwesomeAssertions;
using EricksonLopez.Resilience.Classification;
using Xunit;

namespace EricksonLopez.Resilience.Tests.Classification;

[Collection("CoreStaticStateTests")]
public sealed class ResultRetryClassifierNativeAotTests
{
    private readonly ResultRetryClassifier _classifier = ResultRetryClassifier.Instance;

    [Theory]
    [InlineData(1205, RetryabilityDecision.Retry)] // Deadlock
    [InlineData(3960, RetryabilityDecision.Retry)] // Snapshot isolation conflict
    [InlineData(10053, RetryabilityDecision.Retry)] // Connection aborted
    [InlineData(10054, RetryabilityDecision.Retry)] // Connection reset
    [InlineData(10060, RetryabilityDecision.Retry)] // Connection timeout
    [InlineData(40613, RetryabilityDecision.Retry)] // Azure SQL DB unavailable
    [InlineData(40197, RetryabilityDecision.Retry)] // Azure SQL error processing request
    [InlineData(40501, RetryabilityDecision.Retry)] // Azure SQL service busy
    public void ClassifyException_SqlServer_DeadlockAndTransientCodes_ClassifiedAsRetry(int errorCode, RetryabilityDecision expected)
    {
        var ex = new SqlException { Number = errorCode };
        _classifier.ClassifyException(ex).Should().Be(expected);
    }

    [Theory]
    [InlineData(547, RetryabilityDecision.Undetermined)] // Foreign Key Violation
    [InlineData(2627, RetryabilityDecision.Undetermined)] // Unique Constraint Violation
    [InlineData(208, RetryabilityDecision.Undetermined)] // Invalid Object Name
    public void ClassifyException_SqlServer_NonTransientCodes_ClassifiedAsUndetermined(int errorCode, RetryabilityDecision expected)
    {
        var ex = new SqlException { Number = errorCode };
        _classifier.ClassifyException(ex).Should().Be(expected);
    }

    [Theory]
    [InlineData("40P01", RetryabilityDecision.Retry)] // Deadlock detected
    [InlineData("40001", RetryabilityDecision.Retry)] // Serialization failure
    [InlineData("08000", RetryabilityDecision.Retry)] // Connection exception
    [InlineData("08003", RetryabilityDecision.Retry)] // Connection does not exist
    [InlineData("08006", RetryabilityDecision.Retry)] // Connection failure
    [InlineData("57P01", RetryabilityDecision.Retry)] // Admin shutdown
    public void ClassifyException_PostgreSql_DeadlockAndTransientCodes_ClassifiedAsRetry(string sqlState, RetryabilityDecision expected)
    {
        var ex = new PostgresException { SqlState = sqlState };
        _classifier.ClassifyException(ex).Should().Be(expected);
    }

    [Theory]
    [InlineData("23505", RetryabilityDecision.Undetermined)] // Unique violation
    [InlineData("42P01", RetryabilityDecision.Undetermined)] // Undefined table
    public void ClassifyException_PostgreSql_NonTransientCodes_ClassifiedAsUndetermined(string sqlState, RetryabilityDecision expected)
    {
        var ex = new PostgresException { SqlState = sqlState };
        _classifier.ClassifyException(ex).Should().Be(expected);
    }

    [Theory]
    [InlineData(1213, RetryabilityDecision.Retry)] // Deadlock found when trying to get lock
    [InlineData(1205, RetryabilityDecision.Retry)] // Lock wait timeout exceeded
    public void ClassifyException_MySql_DeadlockAndTransientCodes_ClassifiedAsRetry(int errorCode, RetryabilityDecision expected)
    {
        var ex = new MySqlException { Number = errorCode };
        _classifier.ClassifyException(ex).Should().Be(expected);
    }

    [Fact]
    public void ClassifyException_MySql_NonTransientCode_ClassifiedAsUndetermined()
    {
        var ex = new MySqlException { Number = 1062 }; // Duplicate entry
        _classifier.ClassifyException(ex).Should().Be(RetryabilityDecision.Undetermined);
    }

    [Fact]
    public void ClassifyException_WrappedDeadlockException_ClassifiedAsRetry()
    {
        var rootSqlEx = new SqlException { Number = 1205 };
        var wrappedEx = new InvalidOperationException("Repository failure", rootSqlEx);

        _classifier.ClassifyException(wrappedEx).Should().Be(RetryabilityDecision.Retry);
    }

    [Fact]
    public void RegisterDatabaseClassifier_CustomDelegate_EvaluatesCorrectly()
    {
        try
        {
            var customEx = new InvalidDataException("Simulated driver deadlock");
            _classifier.ClassifyException(customEx).Should().Be(RetryabilityDecision.Undetermined);

            ResultRetryClassifier.RegisterDatabaseClassifier(ex => ex is InvalidDataException);

            _classifier.ClassifyException(customEx).Should().Be(RetryabilityDecision.Retry);
        }
        finally
        {
            ResultRetryClassifier.ClearDatabaseClassifiers();
        }
    }

    [Fact]
    public void RegisterDatabaseClassifier_CustomInterface_EvaluatesCorrectly()
    {
        try
        {
            var classifier = new TestClassifier();
            ResultRetryClassifier.RegisterDatabaseClassifier(classifier);

            var customEx = new FormatException("Driver formatting error");
            _classifier.ClassifyException(customEx).Should().Be(RetryabilityDecision.Retry);
        }
        finally
        {
            ResultRetryClassifier.ClearDatabaseClassifiers();
        }
    }

    private sealed class TestClassifier : IDatabaseTransientClassifier
    {
        public bool IsTransient(Exception exception) => exception is FormatException;
    }
}
