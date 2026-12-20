```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
INTEL XEON PLATINUM 8573C 3.20GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host]    : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET 9.0  : .NET 9.0.23 (9.0.23, 9.0.2326.52216), X64 RyuJIT x86-64-v4
  .NET 10.0 : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET 8.0  : .NET 8.0.34 (8.0.34, 8.0.3426.52217), X64 RyuJIT x86-64-v4


```
| Method                     | Job       | Runtime   | Mean     | Error    | StdDev   | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
|--------------------------- |---------- |---------- |---------:|---------:|---------:|------:|--------:|-------:|----------:|------------:|
| DirectPollyExecution       | .NET 9.0  | .NET 9.0  | 190.1 ns |  1.32 ns |  1.24 ns |  0.84 |    0.01 |      - |         - |          NA |
| DirectPollyExecution       | .NET 10.0 | .NET 10.0 | 192.0 ns |  1.55 ns |  1.45 ns |  0.84 |    0.01 |      - |         - |          NA |
| DirectPollyExecution       | .NET 8.0  | .NET 8.0  | 227.3 ns |  2.31 ns |  1.81 ns |  1.00 |    0.01 |      - |         - |          NA |
| EcosystemPipelineExecution | .NET 10.0 | .NET 10.0 | 291.0 ns |  1.59 ns |  1.41 ns |  1.28 |    0.01 | 0.0014 |     144 B |          NA |
| EcosystemPipelineExecution | .NET 9.0  | .NET 9.0  | 354.9 ns |  1.80 ns |  1.68 ns |  1.56 |    0.01 | 0.0014 |     144 B |          NA |
| ResultResilientExecution   | .NET 10.0 | .NET 10.0 | 388.2 ns |  4.15 ns |  3.89 ns |  1.71 |    0.02 | 0.0014 |     144 B |          NA |
| EcosystemExecutorExecution | .NET 10.0 | .NET 10.0 | 397.8 ns |  2.87 ns |  2.55 ns |  1.75 |    0.02 | 0.0014 |     144 B |          NA |
| EcosystemPipelineExecution | .NET 8.0  | .NET 8.0  | 400.8 ns |  2.87 ns |  2.54 ns |  1.76 |    0.02 | 0.0014 |     144 B |          NA |
| ResultResilientExecution   | .NET 9.0  | .NET 9.0  | 429.8 ns |  3.46 ns |  3.23 ns |  1.89 |    0.02 | 0.0014 |     144 B |          NA |
| ResultResilientExecution   | .NET 8.0  | .NET 8.0  | 470.3 ns |  4.78 ns |  4.47 ns |  2.07 |    0.02 | 0.0014 |     144 B |          NA |
| EcosystemExecutorExecution | .NET 8.0  | .NET 8.0  | 527.8 ns |  3.95 ns |  3.70 ns |  2.32 |    0.02 | 0.0010 |     144 B |          NA |
| EcosystemExecutorExecution | .NET 9.0  | .NET 9.0  | 619.5 ns | 11.84 ns | 11.62 ns |  2.73 |    0.05 | 0.0010 |     144 B |          NA |
