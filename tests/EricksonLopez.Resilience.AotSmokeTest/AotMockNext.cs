// Copyright © Erickson Lopez. MIT License.
using System.Data.Common;
using System.Threading.Tasks;
using EricksonLopez.Mediator;
using EricksonLopez.Result;

namespace EricksonLopez.Resilience.NativeAotTests;

public struct AotMockNext : INext<Result<string>>
{
    public ValueTask<Result<string>> InvokeAsync()
    {
        return ValueTask.FromResult(Result<string>.Success("AotQuerySuccess"));
    }
}

public sealed class SimulatedSqlDeadlockException : DbException
{
    public SimulatedSqlDeadlockException(int errorCode)
        : base("Transaction was deadlocked on lock resources")
    {
        ErrorCode = errorCode;
    }

    public override int ErrorCode { get; }
}

public sealed class SimulatedPostgresDeadlockException : DbException
{
    public SimulatedPostgresDeadlockException(string sqlState)
        : base("deadlock detected")
    {
        SqlState = sqlState;
    }

    public override string? SqlState { get; }
}
