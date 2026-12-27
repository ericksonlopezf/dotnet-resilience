```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon 6975P-C 2.70GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host]    : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET 10.0 : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET 9.0  : .NET 9.0.23 (9.0.23, 9.0.2326.52216), X64 RyuJIT x86-64-v4
  .NET 8.0  : .NET 8.0.34 (8.0.34, 8.0.3426.52217), X64 RyuJIT x86-64-v4


```
| Method                        | Job       | Runtime   | Mean     | Error   | StdDev  | Ratio | Gen0   | Allocated | Alloc Ratio |
|------------------------------ |---------- |---------- |---------:|--------:|--------:|------:|-------:|----------:|------------:|
| ClosedCircuitHealthyExecution | .NET 10.0 | .NET 10.0 | 288.5 ns | 4.60 ns | 4.31 ns |  0.67 | 0.0019 |     168 B |        1.00 |
| ClosedCircuitHealthyExecution | .NET 9.0  | .NET 9.0  | 331.3 ns | 1.27 ns | 1.19 ns |  0.76 | 0.0019 |     168 B |        1.00 |
| ClosedCircuitHealthyExecution | .NET 8.0  | .NET 8.0  | 433.1 ns | 4.39 ns | 4.11 ns |  1.00 | 0.0019 |     168 B |        1.00 |
