```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon 6975P-C 2.70GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host]    : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET 10.0 : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET 9.0  : .NET 9.0.23 (9.0.23, 9.0.2326.52216), X64 RyuJIT x86-64-v4
  .NET 8.0  : .NET 8.0.34 (8.0.34, 8.0.3426.52217), X64 RyuJIT x86-64-v4


```
| Method                     | Job       | Runtime   | Mean     | Error   | StdDev  | Ratio | Gen0   | Allocated | Alloc Ratio |
|--------------------------- |---------- |---------- |---------:|--------:|--------:|------:|-------:|----------:|------------:|
| DirectPollyExecution       | .NET 10.0 | .NET 10.0 | 160.7 ns | 0.89 ns | 0.83 ns |  0.85 |      - |         - |          NA |
| DirectPollyExecution       | .NET 9.0  | .NET 9.0  | 171.5 ns | 0.74 ns | 0.69 ns |  0.91 |      - |         - |          NA |
| DirectPollyExecution       | .NET 8.0  | .NET 8.0  | 188.7 ns | 0.60 ns | 0.56 ns |  1.00 |      - |         - |          NA |
| EcosystemPipelineExecution | .NET 10.0 | .NET 10.0 | 231.8 ns | 0.53 ns | 0.42 ns |  1.23 | 0.0017 |     144 B |          NA |
| EcosystemPipelineExecution | .NET 9.0  | .NET 9.0  | 290.2 ns | 1.51 ns | 1.41 ns |  1.54 | 0.0014 |     144 B |          NA |
| ResultResilientExecution   | .NET 10.0 | .NET 10.0 | 324.2 ns | 1.11 ns | 1.03 ns |  1.72 | 0.0014 |     144 B |          NA |
| EcosystemPipelineExecution | .NET 8.0  | .NET 8.0  | 329.0 ns | 1.52 ns | 1.42 ns |  1.74 | 0.0014 |     144 B |          NA |
| EcosystemExecutorExecution | .NET 10.0 | .NET 10.0 | 338.9 ns | 1.51 ns | 1.41 ns |  1.80 | 0.0014 |     144 B |          NA |
| ResultResilientExecution   | .NET 9.0  | .NET 9.0  | 365.9 ns | 2.34 ns | 2.19 ns |  1.94 | 0.0014 |     144 B |          NA |
| ResultResilientExecution   | .NET 8.0  | .NET 8.0  | 390.6 ns | 0.96 ns | 0.90 ns |  2.07 | 0.0014 |     144 B |          NA |
| EcosystemExecutorExecution | .NET 8.0  | .NET 8.0  | 446.9 ns | 1.31 ns | 1.22 ns |  2.37 | 0.0014 |     144 B |          NA |
| EcosystemExecutorExecution | .NET 9.0  | .NET 9.0  | 526.5 ns | 1.51 ns | 1.26 ns |  2.79 | 0.0010 |     144 B |          NA |
