# Async V2 (Runtime-Async) Benchmarks

These benchmarks measure the impact of .NET's **runtime-async** feature (async v2)
on the Azure Functions isolated worker invocation pipeline.

## Prerequisites

- .NET 11 SDK (as specified in repo root `global.json`)
- Windows, Linux, or macOS

## Quick Start

```powershell
# From this directory:
.\run-benchmarks.ps1

# Run only baseline comparisons:
.\run-benchmarks.ps1 -Filter '*Baseline*'

# Run only pipeline simulations:
.\run-benchmarks.ps1 -Filter '*Pipeline*'

# Full-quality run (slower, more iterations):
.\run-benchmarks.ps1 -Job default
```

## What's Being Measured

### Key Insight

Runtime-async (async v2) eliminates state machine allocations for `async` methods that:
1. Return **`ValueTask`** or **`ValueTask<T>`**
2. Await operations that complete synchronously

Methods returning **`Task`** or **`Task<T>`** are forced into v1-style allocation regardless.

### Benchmark Groups

| Group | Purpose |
|-------|---------|
| `AsyncMethodBaselineBenchmarks` | Isolated proof: Task vs ValueTask with runtime-async |
| `InvocationPipelineBenchmarks` | Simulates the real worker pipeline structure |

### Pipeline Scenarios

| Benchmark | What It Shows |
|-----------|---------------|
| `CurrentPipeline_TaskBased` | Today's pipeline — all `Task`, no async v2 benefit |
| `CurrentPipeline_SyncUserFunction` | Today's pipeline with sync handler — still allocates per layer |
| `HybridPipeline_*` | Today's reality: ValueTask executor in Task middleware — limited benefit |
| `ProposedPipeline_ValueTaskBased` | **Potential**: if pipeline were refactored to ValueTask |
| `ProposedPipeline_AsyncUserFunction` | **Potential**: ValueTask pipeline + async user code |

## Understanding Results

Compare the **Allocated** column between `runtime-async-OFF` and `runtime-async-ON` runs:

- **Task-based methods**: Same allocation in both (runtime-async doesn't help)
- **ValueTask-based methods**: Reduced/zero allocation with runtime-async ON
- **Pipeline comparison**: Shows the cost of today's Task-based design vs. potential

## Architecture Context

The current Azure Functions worker invocation chain:

```
InvocationHandler.InvokeAsync        → async Task<InvocationResponse>
  FunctionsApplication.InvokeFunctionAsync → async Task
    FunctionExecutionDelegate              → delegate returning Task
      OutputBindingsMiddleware.Invoke      → async Task
        DefaultFunctionExecutor.ExecuteAsync → async ValueTask  ← only ValueTask!
          IMethodInvoker.InvokeAsync       → Task<T> (not async, passthrough)
            User function
```

Only `DefaultFunctionExecutor.ExecuteAsync` returns `ValueTask` today. All other layers
force v1-style allocation. The "Proposed" benchmarks show what happens if the entire
chain is converted to `ValueTask`.

## Manual Comparison

After running, compare markdown reports:

```
artifacts/runtime-async-OFF/results/*.md
artifacts/runtime-async-ON/results/*.md
```

Look for allocation differences in the `Allocated` column.
