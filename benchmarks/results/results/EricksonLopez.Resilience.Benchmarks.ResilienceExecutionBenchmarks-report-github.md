```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
INTEL XEON PLATINUM 8573C 3.07GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host]    : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET 10.0 : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET 9.0  : .NET 9.0.23 (9.0.23, 9.0.2326.52216), X64 RyuJIT x86-64-v4
  .NET 8.0  : .NET 8.0.34 (8.0.34, 8.0.3426.52217), X64 RyuJIT x86-64-v4


```
| Method                     | Job       | Runtime   | Mean     | Error   | StdDev  | Ratio | Gen0   | Allocated | Alloc Ratio |
|--------------------------- |---------- |---------- |---------:|--------:|--------:|------:|-------:|----------:|------------:|
| DirectPollyExecution       | .NET 10.0 | .NET 10.0 | 207.9 ns | 0.58 ns | 0.48 ns |  0.86 |      - |         - |          NA |
| DirectPollyExecution       | .NET 9.0  | .NET 9.0  | 227.7 ns | 0.23 ns | 0.19 ns |  0.94 |      - |         - |          NA |
| DirectPollyExecution       | .NET 8.0  | .NET 8.0  | 241.8 ns | 0.70 ns | 0.65 ns |  1.00 |      - |         - |          NA |
| EcosystemPipelineExecution | .NET 10.0 | .NET 10.0 | 308.8 ns | 2.80 ns | 2.49 ns |  1.28 | 0.0014 |     144 B |          NA |
| EcosystemPipelineExecution | .NET 9.0  | .NET 9.0  | 372.1 ns | 1.72 ns | 1.52 ns |  1.54 | 0.0014 |     144 B |          NA |
| ResultResilientExecution   | .NET 10.0 | .NET 10.0 | 410.9 ns | 1.30 ns | 1.15 ns |  1.70 | 0.0014 |     144 B |          NA |
| EcosystemPipelineExecution | .NET 8.0  | .NET 8.0  | 425.8 ns | 3.19 ns | 2.99 ns |  1.76 | 0.0014 |     144 B |          NA |
| EcosystemExecutorExecution | .NET 10.0 | .NET 10.0 | 431.3 ns | 1.92 ns | 1.60 ns |  1.78 | 0.0014 |     144 B |          NA |
| ResultResilientExecution   | .NET 9.0  | .NET 9.0  | 461.7 ns | 1.49 ns | 1.32 ns |  1.91 | 0.0014 |     144 B |          NA |
| ResultResilientExecution   | .NET 8.0  | .NET 8.0  | 511.7 ns | 1.81 ns | 1.51 ns |  2.12 | 0.0010 |     144 B |          NA |
| EcosystemExecutorExecution | .NET 8.0  | .NET 8.0  | 583.2 ns | 0.67 ns | 0.56 ns |  2.41 | 0.0010 |     144 B |          NA |
| EcosystemExecutorExecution | .NET 9.0  | .NET 9.0  | 702.5 ns | 3.24 ns | 2.70 ns |  2.91 | 0.0010 |     144 B |          NA |
