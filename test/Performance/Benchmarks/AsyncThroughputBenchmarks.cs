// Copyright (c) .NET Foundation. All rights reserved.
// Licensed under the MIT License. See License.txt in the project root for license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace Microsoft.Azure.Functions.Worker.Benchmarks;

/// <summary>
/// Throughput-focused benchmarks for async v2 (runtime-async).
/// 
/// Instead of measuring per-operation allocation, these measure how many concurrent
/// async operations can complete in a given time. At high concurrency, state machine
/// heap allocations cause GC pressure that throttles throughput.
///
/// Scenarios:
/// 1. High-concurrency burst: fire N concurrent async ops, measure total completion time
/// 2. Sustained throughput: continuously queue work, measure ops/sec
/// 3. Pipeline throughput: concurrent multi-layer async chains (Functions-like)
/// </summary>
[MemoryDiagnoser]
[ShortRunJob]
public class AsyncThroughputBenchmarks
{
    /// <summary>
    /// Number of concurrent async operations to fire.
    /// Higher values amplify GC pressure differences.
    /// </summary>
    [Params(100, 1000)]
    public int Concurrency { get; set; }

    // ========================================================================
    // Burst throughput: fire N operations concurrently, wait for all
    // ========================================================================

    /// <summary>
    /// Fire N concurrent Task-returning async methods, each with real suspension.
    /// With runtime-async OFF: N state machine allocations → GC pressure at scale.
    /// </summary>
    [Benchmark(Baseline = true)]
    public Task Burst_Task()
    {
        var tasks = new Task[Concurrency];
        for (int i = 0; i < Concurrency; i++)
        {
            tasks[i] = SimulateWork_Task();
        }
        return Task.WhenAll(tasks);
    }

    /// <summary>
    /// Fire N concurrent ValueTask-returning async methods.
    /// With runtime-async ON: state machines stay on stack → less GC pressure.
    /// </summary>
    [Benchmark]
    public Task Burst_ValueTask()
    {
        var tasks = new Task[Concurrency];
        for (int i = 0; i < Concurrency; i++)
        {
            tasks[i] = SimulateWork_ValueTask().AsTask();
        }
        return Task.WhenAll(tasks);
    }

    // ========================================================================
    // Pipeline throughput: N concurrent 3-layer pipelines (like Functions serving
    // N concurrent requests through middleware → executor → user function)
    // ========================================================================

    /// <summary>
    /// N concurrent Functions-style invocations, Task-based pipeline.
    /// Each invocation: middleware → executor → user function with I/O.
    /// At high concurrency: 3N state machine allocations.
    /// </summary>
    [Benchmark]
    public Task Pipeline_Burst_Task()
    {
        var tasks = new Task[Concurrency];
        for (int i = 0; i < Concurrency; i++)
        {
            tasks[i] = TaskPipeline_Middleware();
        }
        return Task.WhenAll(tasks);
    }

    /// <summary>
    /// N concurrent Functions-style invocations, ValueTask-based pipeline.
    /// With runtime-async ON: 0 state machine allocations across all layers.
    /// </summary>
    [Benchmark]
    public Task Pipeline_Burst_ValueTask()
    {
        var tasks = new Task[Concurrency];
        for (int i = 0; i < Concurrency; i++)
        {
            tasks[i] = ValueTaskPipeline_Middleware().AsTask();
        }
        return Task.WhenAll(tasks);
    }

    // ========================================================================
    // Deep async chains: models deeply nested async calls (common in DI-heavy apps)
    // Each level suspends, so with v1 you get N allocations per call
    // ========================================================================

    /// <summary>
    /// N concurrent deep async chains (10 levels deep), Task-based.
    /// 10N state machine allocations per burst.
    /// </summary>
    [Benchmark]
    public Task DeepChain_Burst_Task()
    {
        var tasks = new Task[Concurrency];
        for (int i = 0; i < Concurrency; i++)
        {
            tasks[i] = DeepChain_Task(10);
        }
        return Task.WhenAll(tasks);
    }

    /// <summary>
    /// N concurrent deep async chains (10 levels deep), ValueTask-based.
    /// With runtime-async: 0 state machine allocations regardless of depth.
    /// </summary>
    [Benchmark]
    public Task DeepChain_Burst_ValueTask()
    {
        var tasks = new Task[Concurrency];
        for (int i = 0; i < Concurrency; i++)
        {
            tasks[i] = DeepChain_ValueTask(10).AsTask();
        }
        return Task.WhenAll(tasks);
    }

    // ========================================================================
    // Implementations
    // ========================================================================

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task SimulateWork_Task()
    {
        await Task.Yield();
        await Task.Yield();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async ValueTask SimulateWork_ValueTask()
    {
        await Task.Yield();
        await Task.Yield();
    }

    // --- Task-based pipeline ---

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task TaskPipeline_Middleware()
    {
        await Task.Yield(); // middleware does auth check
        await TaskPipeline_Executor();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task TaskPipeline_Executor()
    {
        await Task.Yield(); // executor setup
        await TaskPipeline_UserFunction();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task TaskPipeline_UserFunction()
    {
        await Task.Yield(); // user function does I/O
    }

    // --- ValueTask-based pipeline ---

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async ValueTask ValueTaskPipeline_Middleware()
    {
        await Task.Yield();
        await ValueTaskPipeline_Executor();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async ValueTask ValueTaskPipeline_Executor()
    {
        await Task.Yield();
        await ValueTaskPipeline_UserFunction();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async ValueTask ValueTaskPipeline_UserFunction()
    {
        await Task.Yield();
    }

    // --- Deep chains ---

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task DeepChain_Task(int depth)
    {
        await Task.Yield();
        if (depth > 1)
        {
            await DeepChain_Task(depth - 1);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async ValueTask DeepChain_ValueTask(int depth)
    {
        await Task.Yield();
        if (depth > 1)
        {
            await DeepChain_ValueTask(depth - 1);
        }
    }
}
