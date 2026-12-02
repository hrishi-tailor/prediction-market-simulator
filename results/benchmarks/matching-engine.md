```

BenchmarkDotNet v0.15.8, macOS Tahoe 26.2 (25C56) [Darwin 25.2.0]
Apple M4 Pro, 1 CPU, 12 logical and 12 physical cores
.NET SDK 8.0.134
  [Host]     : .NET 8.0.34 (8.0.34, 8.0.3426.52217), Arm64 RyuJIT armv8.0-a
  Job-GOMZNI : .NET 8.0.34 (8.0.34, 8.0.3426.52217), Arm64 RyuJIT armv8.0-a

InvocationCount=1  IterationCount=20  RunStrategy=Monitoring  
UnrollFactor=1  WarmupCount=5  

```
| Method        | Depth | Mean     | Error   | StdDev  | Gen0   | Allocated |
|-------------- |------ |---------:|--------:|--------:|-------:|----------:|
| **ProcessOrders** | **10**    | **102.8 ns** | **0.93 ns** | **1.07 ns** | **0.0200** |     **168 B** |
| **ProcessOrders** | **100**   | **104.4 ns** | **0.99 ns** | **1.14 ns** | **0.0200** |     **169 B** |
| **ProcessOrders** | **1000**  | **112.3 ns** | **1.48 ns** | **1.71 ns** | **0.0200** |     **170 B** |
