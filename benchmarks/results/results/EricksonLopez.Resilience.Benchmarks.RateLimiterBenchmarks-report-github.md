```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V74 3.69GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host]    : .NET 10.0.15 (10.0.15, 10.0.1526.53008), X64 RyuJIT x86-64-v4
  .NET 10.0 : .NET 10.0.15 (10.0.15, 10.0.1526.53008), X64 RyuJIT x86-64-v4
  .NET 9.0  : .NET 9.0.23 (9.0.23, 9.0.2326.52216), X64 RyuJIT x86-64-v4
  .NET 8.0  : .NET 8.0.34 (8.0.34, 8.0.3426.52217), X64 RyuJIT x86-64-v4


```
| Method             | Job       | Runtime   | Mean     | Error   | StdDev  | Ratio | Gen0   | Allocated | Alloc Ratio |
|------------------- |---------- |---------- |---------:|--------:|--------:|------:|-------:|----------:|------------:|
| PermittedExecution | .NET 10.0 | .NET 10.0 | 270.5 ns | 1.15 ns | 1.02 ns |  0.73 | 0.0110 |     184 B |        1.00 |
| PermittedExecution | .NET 9.0  | .NET 9.0  | 326.1 ns | 2.66 ns | 2.36 ns |  0.88 | 0.0110 |     184 B |        1.00 |
| PermittedExecution | .NET 8.0  | .NET 8.0  | 371.2 ns | 1.41 ns | 1.18 ns |  1.00 | 0.0110 |     184 B |        1.00 |
