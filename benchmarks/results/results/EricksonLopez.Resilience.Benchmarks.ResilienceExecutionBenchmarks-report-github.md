```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V74 3.64GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host]    : .NET 10.0.15 (10.0.15, 10.0.1526.53008), X64 RyuJIT x86-64-v4
  .NET 10.0 : .NET 10.0.15 (10.0.15, 10.0.1526.53008), X64 RyuJIT x86-64-v4
  .NET 9.0  : .NET 9.0.23 (9.0.23, 9.0.2326.52216), X64 RyuJIT x86-64-v4
  .NET 8.0  : .NET 8.0.34 (8.0.34, 8.0.3426.52217), X64 RyuJIT x86-64-v4


```
| Method                     | Job       | Runtime   | Mean     | Error   | StdDev  | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
|--------------------------- |---------- |---------- |---------:|--------:|--------:|------:|--------:|-------:|----------:|------------:|
| DirectPollyExecution       | .NET 10.0 | .NET 10.0 | 183.0 ns | 0.29 ns | 0.23 ns |  0.86 |    0.00 |      - |         - |          NA |
| DirectPollyExecution       | .NET 9.0  | .NET 9.0  | 186.1 ns | 2.39 ns | 2.23 ns |  0.87 |    0.01 |      - |         - |          NA |
| DirectPollyExecution       | .NET 8.0  | .NET 8.0  | 213.0 ns | 0.85 ns | 0.76 ns |  1.00 |    0.00 |      - |         - |          NA |
| EcosystemPipelineExecution | .NET 10.0 | .NET 10.0 | 265.3 ns | 2.11 ns | 1.76 ns |  1.25 |    0.01 | 0.0086 |     144 B |          NA |
| EcosystemPipelineExecution | .NET 9.0  | .NET 9.0  | 329.4 ns | 1.51 ns | 1.41 ns |  1.55 |    0.01 | 0.0086 |     144 B |          NA |
| EcosystemPipelineExecution | .NET 8.0  | .NET 8.0  | 372.8 ns | 0.36 ns | 0.32 ns |  1.75 |    0.01 | 0.0086 |     144 B |          NA |
| EcosystemExecutorExecution | .NET 10.0 | .NET 10.0 | 379.9 ns | 1.27 ns | 1.06 ns |  1.78 |    0.01 | 0.0086 |     144 B |          NA |
| ResultResilientExecution   | .NET 10.0 | .NET 10.0 | 385.3 ns | 0.34 ns | 0.28 ns |  1.81 |    0.01 | 0.0086 |     144 B |          NA |
| ResultResilientExecution   | .NET 9.0  | .NET 9.0  | 457.1 ns | 1.35 ns | 1.26 ns |  2.15 |    0.01 | 0.0086 |     144 B |          NA |
| EcosystemExecutorExecution | .NET 9.0  | .NET 9.0  | 469.4 ns | 0.97 ns | 0.86 ns |  2.20 |    0.01 | 0.0086 |     144 B |          NA |
| ResultResilientExecution   | .NET 8.0  | .NET 8.0  | 498.3 ns | 1.77 ns | 1.48 ns |  2.34 |    0.01 | 0.0086 |     144 B |          NA |
| EcosystemExecutorExecution | .NET 8.0  | .NET 8.0  | 507.0 ns | 4.17 ns | 3.90 ns |  2.38 |    0.02 | 0.0086 |     144 B |          NA |
