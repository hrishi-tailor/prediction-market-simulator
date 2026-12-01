# Learning notes

This file explains each major component, the C# features it uses, and why. It grows with
each milestone.

## The solution and its projects

A .NET **solution** (`PredictionMarketSimulator.sln`) groups several **projects**. Each project
(`.csproj`) compiles to one assembly: a `.dll` library or an executable.

| Project | Kind | Depends on | Role |
|---|---|---|---|
| `src/Exchange` | library | nothing | Order book, matching, fees, event log |
| `src/Agents` | library | Exchange | Trading strategies |
| `src/Simulation` | console app | Agents, Exchange | Runs experiments and writes CSV |
| `tests/Tests` | xUnit tests | all three | Correctness checks run in CI |
| `benchmarks/Benchmarks` | console app | Exchange | BenchmarkDotNet throughput |

Why separate projects: the compiler enforces the dependency direction. The engine cannot
accidentally depend on agent code, because `Exchange.csproj` has no reference to `Agents`.
That keeps the engine testable and benchmarkable on its own.

## Shared build settings

`Directory.Build.props` sits at the repo root, and MSBuild applies it to every project
underneath, so settings live in one place:

- `Nullable` = `enable`: **nullable reference types**. A `string` can never be null, while a
  `string?` might be, and the compiler warns when you use a possibly-null value without
  checking it. Many classic bugs become compile-time warnings.
- `TreatWarningsAsErrors`: those warnings fail the build, so they can't pile up.
- `ImplicitUsings`: common namespaces (`System`, `System.Collections.Generic`, `System.Linq`,
  …) are imported automatically.
- `LangVersion` = 12: C# 12, the version that ships with .NET 8.
- `InvariantGlobalization`: number formatting never depends on the machine's locale, so
  CSV output is identical everywhere (a decimal point is always `.`).

`global.json` pins the .NET SDK to 8.0.x. That matters for reproducibility: a seeded
`System.Random` is only guaranteed to give the same sequence within a runtime version.
