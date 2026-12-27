```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon 6975P-C 2.70GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host]    : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET 10.0 : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET 9.0  : .NET 9.0.23 (9.0.23, 9.0.2326.52216), X64 RyuJIT x86-64-v4
  .NET 8.0  : .NET 8.0.34 (8.0.34, 8.0.3426.52217), X64 RyuJIT x86-64-v4


```
| Method             | Job       | Runtime   | Mean     | Error   | StdDev  | Ratio | Gen0   | Allocated | Alloc Ratio |
|------------------- |---------- |---------- |---------:|--------:|--------:|------:|-------:|----------:|------------:|
| PermittedExecution | .NET 10.0 | .NET 10.0 | 230.5 ns | 1.07 ns | 1.00 ns |  0.73 | 0.0021 |     184 B |        1.00 |
| PermittedExecution | .NET 9.0  | .NET 9.0  | 300.7 ns | 1.67 ns | 1.56 ns |  0.95 | 0.0019 |     184 B |        1.00 |
| PermittedExecution | .NET 8.0  | .NET 8.0  | 315.4 ns | 1.42 ns | 1.26 ns |  1.00 | 0.0019 |     184 B |        1.00 |
