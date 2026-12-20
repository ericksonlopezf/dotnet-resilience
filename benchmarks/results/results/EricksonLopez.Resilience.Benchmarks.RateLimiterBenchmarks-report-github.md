```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
INTEL XEON PLATINUM 8573C 3.20GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host]    : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET 10.0 : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET 9.0  : .NET 9.0.23 (9.0.23, 9.0.2326.52216), X64 RyuJIT x86-64-v4
  .NET 8.0  : .NET 8.0.34 (8.0.34, 8.0.3426.52217), X64 RyuJIT x86-64-v4


```
| Method             | Job       | Runtime   | Mean     | Error   | StdDev  | Ratio | Gen0   | Allocated | Alloc Ratio |
|------------------- |---------- |---------- |---------:|--------:|--------:|------:|-------:|----------:|------------:|
| PermittedExecution | .NET 10.0 | .NET 10.0 | 270.9 ns | 2.16 ns | 2.02 ns |  0.73 | 0.0019 |     184 B |        1.00 |
| PermittedExecution | .NET 9.0  | .NET 9.0  | 342.5 ns | 2.23 ns | 1.87 ns |  0.93 | 0.0019 |     184 B |        1.00 |
| PermittedExecution | .NET 8.0  | .NET 8.0  | 369.1 ns | 2.56 ns | 2.39 ns |  1.00 | 0.0019 |     184 B |        1.00 |
