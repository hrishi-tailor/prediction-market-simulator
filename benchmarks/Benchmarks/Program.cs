using BenchmarkDotNet.Running;
using PredictionMarkets.Benchmarks;

// Run in Release:  dotnet run -c Release --project benchmarks/Benchmarks
BenchmarkRunner.Run<MatchingEngineBenchmarks>();
