```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V74 3.64GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host]    : .NET 10.0.15 (10.0.15, 10.0.1526.53008), X64 RyuJIT x86-64-v4
  .NET 10.0 : .NET 10.0.15 (10.0.15, 10.0.1526.53008), X64 RyuJIT x86-64-v4
  .NET 9.0  : .NET 9.0.23 (9.0.23, 9.0.2326.52216), X64 RyuJIT x86-64-v4
  .NET 8.0  : .NET 8.0.34 (8.0.34, 8.0.3426.52217), X64 RyuJIT x86-64-v4


```
| Method                        | Job       | Runtime   | Mean     | Error   | StdDev  | Ratio | Gen0   | Allocated | Alloc Ratio |
|------------------------------ |---------- |---------- |---------:|--------:|--------:|------:|-------:|----------:|------------:|
| ClosedCircuitHealthyExecution | .NET 10.0 | .NET 10.0 | 338.8 ns | 2.58 ns | 2.41 ns |  0.63 | 0.0100 |     168 B |        1.00 |
| ClosedCircuitHealthyExecution | .NET 9.0  | .NET 9.0  | 391.6 ns | 1.00 ns | 0.83 ns |  0.72 | 0.0100 |     168 B |        1.00 |
| ClosedCircuitHealthyExecution | .NET 8.0  | .NET 8.0  | 540.6 ns | 1.57 ns | 1.22 ns |  1.00 | 0.0095 |     168 B |        1.00 |
