```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V74 3.69GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host]    : .NET 10.0.15 (10.0.15, 10.0.1526.53008), X64 RyuJIT x86-64-v4
  .NET 10.0 : .NET 10.0.15 (10.0.15, 10.0.1526.53008), X64 RyuJIT x86-64-v4
  .NET 9.0  : .NET 9.0.23 (9.0.23, 9.0.2326.52216), X64 RyuJIT x86-64-v4
  .NET 8.0  : .NET 8.0.34 (8.0.34, 8.0.3426.52217), X64 RyuJIT x86-64-v4


```
| Method                     | Job       | Runtime   | Mean     | Error   | StdDev  | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
|--------------------------- |---------- |---------- |---------:|--------:|--------:|------:|--------:|-------:|----------:|------------:|
| DirectPollyExecution       | .NET 10.0 | .NET 10.0 | 173.6 ns | 1.02 ns | 0.91 ns |  0.83 |    0.01 |      - |         - |          NA |
| DirectPollyExecution       | .NET 9.0  | .NET 9.0  | 190.7 ns | 3.85 ns | 5.40 ns |  0.92 |    0.03 |      - |         - |          NA |
| DirectPollyExecution       | .NET 8.0  | .NET 8.0  | 208.1 ns | 0.99 ns | 0.93 ns |  1.00 |    0.01 |      - |         - |          NA |
| EcosystemPipelineExecution | .NET 10.0 | .NET 10.0 | 273.8 ns | 0.46 ns | 0.38 ns |  1.32 |    0.01 | 0.0086 |     144 B |          NA |
| EcosystemPipelineExecution | .NET 9.0  | .NET 9.0  | 330.6 ns | 3.48 ns | 3.09 ns |  1.59 |    0.02 | 0.0086 |     144 B |          NA |
| ResultResilientExecution   | .NET 10.0 | .NET 10.0 | 371.9 ns | 1.16 ns | 1.08 ns |  1.79 |    0.01 | 0.0086 |     144 B |          NA |
| EcosystemPipelineExecution | .NET 8.0  | .NET 8.0  | 381.9 ns | 2.45 ns | 2.17 ns |  1.84 |    0.01 | 0.0086 |     144 B |          NA |
| EcosystemExecutorExecution | .NET 10.0 | .NET 10.0 | 405.2 ns | 1.87 ns | 1.66 ns |  1.95 |    0.01 | 0.0086 |     144 B |          NA |
| ResultResilientExecution   | .NET 9.0  | .NET 9.0  | 414.0 ns | 3.34 ns | 3.12 ns |  1.99 |    0.02 | 0.0086 |     144 B |          NA |
| EcosystemExecutorExecution | .NET 9.0  | .NET 9.0  | 463.1 ns | 2.73 ns | 2.42 ns |  2.22 |    0.01 | 0.0086 |     144 B |          NA |
| ResultResilientExecution   | .NET 8.0  | .NET 8.0  | 464.1 ns | 2.37 ns | 2.22 ns |  2.23 |    0.01 | 0.0086 |     144 B |          NA |
| EcosystemExecutorExecution | .NET 8.0  | .NET 8.0  | 511.3 ns | 9.54 ns | 8.92 ns |  2.46 |    0.04 | 0.0086 |     144 B |          NA |
