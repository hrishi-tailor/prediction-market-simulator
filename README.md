# Prediction Market Exchange Simulator

An agent-based simulator of a binary prediction-market exchange, written in C#. It tests which
mechanisms (liquidity, tick size, fees, noise traders who like longshots) produce the
favourite–longshot bias measured in
[Are Prediction Markets Calibrated?](https://github.com/hrishi-tailor/prediction-market-calibration),
and compares the simulated calibration slopes with the real Kalshi numbers.

Work in progress. The full write-up (design, results, limitations, how to run) comes with the
last milestone.

## Build and test

Requires the .NET 8 SDK.

```bash
dotnet build
dotnet test
```
