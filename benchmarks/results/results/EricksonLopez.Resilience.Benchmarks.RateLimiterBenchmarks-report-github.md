```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V74 3.64GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host]    : .NET 10.0.15 (10.0.15, 10.0.1526.53008), X64 RyuJIT x86-64-v4
  .NET 10.0 : .NET 10.0.15 (10.0.15, 10.0.1526.53008), X64 RyuJIT x86-64-v4
  .NET 9.0  : .NET 9.0.23 (9.0.23, 9.0.2326.52216), X64 RyuJIT x86-64-v4
  .NET 8.0  : .NET 8.0.34 (8.0.34, 8.0.3426.52217), X64 RyuJIT x86-64-v4


```
| Method             | Job       | Runtime   | Mean     | Error   | StdDev  | Ratio | Gen0   | Allocated | Alloc Ratio |
|------------------- |---------- |---------- |---------:|--------:|--------:|------:|-------:|----------:|------------:|
| PermittedExecution | .NET 10.0 | .NET 10.0 | 264.8 ns | 1.26 ns | 1.05 ns |  0.71 | 0.0110 |     184 B |        1.00 |
| PermittedExecution | .NET 9.0  | .NET 9.0  | 325.2 ns | 1.03 ns | 0.92 ns |  0.87 | 0.0110 |     184 B |        1.00 |
| PermittedExecution | .NET 8.0  | .NET 8.0  | 371.7 ns | 1.66 ns | 1.47 ns |  1.00 | 0.0110 |     184 B |        1.00 |
