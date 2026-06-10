// Copyright (c) .NET Foundation. All rights reserved.
// Licensed under the MIT License. See License.txt in the project root for license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace Microsoft.Azure.Functions.Worker.Benchmarks;

/// <summary>
/// Baseline benchmarks showing async v2 (runtime-async) impact on isolated async methods.
/// These demonstrate the fundamental capability: ValueTask-returning async methods benefit
/// from runtime-async by avoiding state machine allocation when the await completes synchronously.
/// Task-returning async methods are forced into v1-style allocation regardless.
/// </summary>
[MemoryDiagnoser]
[ShortRunJob]
public class AsyncMethodBaselineBenchmarks
{
    /// <summary>
    /// Async method returning Task that awaits a completed task.
    /// With runtime-async: still allocates (Task forces v1 path).
    /// </summary>
    [Benchmark(Baseline = true)]
    public Task AsyncTask_CompletedAwait()
    {
        return AsyncTaskImpl();
    }

    /// <summary>
    /// Async method returning ValueTask that awaits a completed task.
    /// With runtime-async: no allocation (state machine lives on stack).
    /// </summary>
    [Benchmark]
    public ValueTask AsyncValueTask_CompletedAwait()
    {
        return AsyncValueTaskImpl();
    }

    /// <summary>
    /// Async method returning Task{T} that awaits a completed task.
    /// With runtime-async: still allocates (Task{T} forces v1 path).
    /// </summary>
    [Benchmark]
    public Task<int> AsyncTaskOfT_CompletedAwait()
    {
        return AsyncTaskOfTImpl();
    }

    /// <summary>
    /// Async method returning ValueTask{T} that awaits a completed task.
    /// With runtime-async: no allocation (state machine lives on stack).
    /// </summary>
    [Benchmark]
    public ValueTask<int> AsyncValueTaskOfT_CompletedAwait()
    {
        return AsyncValueTaskOfTImpl();
    }

    /// <summary>
    /// Chained async ValueTask calls (simulates a pipeline of ValueTask middleware).
    /// With runtime-async: entire chain avoids allocation.
    /// </summary>
    [Benchmark]
    public ValueTask ChainedValueTask_3Deep()
    {
        return ChainedValueTask_Layer1();
    }

    /// <summary>
    /// Chained async Task calls (simulates the current Functions middleware pipeline).
    /// With runtime-async: all layers still allocate.
    /// </summary>
    [Benchmark]
    public Task ChainedTask_3Deep()
    {
        return ChainedTask_Layer1();
    }

    // --- Implementations ---

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task AsyncTaskImpl()
    {
        await Task.CompletedTask;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async ValueTask AsyncValueTaskImpl()
    {
        await Task.CompletedTask;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<int> AsyncTaskOfTImpl()
    {
        await Task.CompletedTask;
        return 42;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async ValueTask<int> AsyncValueTaskOfTImpl()
    {
        await Task.CompletedTask;
        return 42;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async ValueTask ChainedValueTask_Layer1()
    {
        await ChainedValueTask_Layer2();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async ValueTask ChainedValueTask_Layer2()
    {
        await ChainedValueTask_Layer3();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async ValueTask ChainedValueTask_Layer3()
    {
        await Task.CompletedTask;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task ChainedTask_Layer1()
    {
        await ChainedTask_Layer2();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task ChainedTask_Layer2()
    {
        await ChainedTask_Layer3();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task ChainedTask_Layer3()
    {
        await Task.CompletedTask;
    }
}
