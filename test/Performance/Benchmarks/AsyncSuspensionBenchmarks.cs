// Copyright (c) .NET Foundation. All rights reserved.
// Licensed under the MIT License. See License.txt in the project root for license information.

using System.Runtime.CompilerServices;
using System.Threading.Channels;
using BenchmarkDotNet.Attributes;

namespace Microsoft.Azure.Functions.Worker.Benchmarks;

/// <summary>
/// Benchmarks that exercise truly asynchronous code paths — where awaits do NOT complete
/// synchronously. This is where runtime-async (async v2) should show its benefit:
/// avoiding heap allocation of state machines when suspension actually occurs.
///
/// Uses Task.Yield() to force genuine suspension — the continuation is posted to the
/// thread pool, forcing the state machine to be captured. This is the closest simulation
/// to real I/O (HTTP calls, DB queries) without the latency variability.
///
/// Simulates realistic Azure Functions scenarios:
/// - Middleware pipeline with async I/O at each layer
/// - Function invocations that call downstream services
/// - Multiple suspension points per invocation (DB + cache + API patterns)
/// </summary>
[MemoryDiagnoser]
[ShortRunJob]
public class AsyncSuspensionBenchmarks
{
    [GlobalSetup]
    public void Setup()
    {
    }

    // ========================================================================
    // Single suspension: one await that truly suspends (Task.Yield)
    // ========================================================================

    /// <summary>
    /// Task-returning async method with one real suspension point.
    /// Runtime-async: forced into v1 allocation (Task return type).
    /// </summary>
    [Benchmark(Baseline = true)]
    public Task SingleSuspension_Task()
    {
        return SingleSuspension_Task_Impl();
    }

    /// <summary>
    /// ValueTask-returning async method with one real suspension point.
    /// Runtime-async: should avoid state machine heap allocation.
    /// </summary>
    [Benchmark]
    public ValueTask SingleSuspension_ValueTask()
    {
        return SingleSuspension_ValueTask_Impl();
    }

    // ========================================================================
    // Pipeline with suspension: simulates Functions middleware doing real async I/O
    // Each layer yields (simulating a DB call, HTTP call, etc.)
    // ========================================================================

    /// <summary>
    /// Current Functions pattern: Task-based middleware pipeline, 3 layers deep,
    /// each doing real async work. Every layer allocates a state machine.
    /// </summary>
    [Benchmark]
    public Task Pipeline_3Layer_Task()
    {
        return TaskPipeline_Layer1();
    }

    /// <summary>
    /// Proposed Functions pattern: ValueTask-based middleware pipeline, 3 layers deep.
    /// With runtime-async, the entire chain should avoid heap allocation of state machines.
    /// </summary>
    [Benchmark]
    public ValueTask Pipeline_3Layer_ValueTask()
    {
        return ValueTaskPipeline_Layer1();
    }

    // ========================================================================
    // Realistic Functions invocation: middleware → executor → user function
    // Models: OutputBindingsMiddleware → FunctionExecutor → async user handler
    // ========================================================================

    /// <summary>
    /// Models today's Azure Functions invocation: Task-based middleware calls
    /// into an async user function that does I/O (e.g., HTTP client call).
    /// </summary>
    [Benchmark]
    public Task FunctionsInvocation_Task()
    {
        return TaskBased_FunctionsInvocation();
    }

    /// <summary>
    /// Models a refactored Azure Functions invocation: ValueTask-based throughout.
    /// The user function does the same I/O but the entire stack uses ValueTask.
    /// </summary>
    [Benchmark]
    public ValueTask FunctionsInvocation_ValueTask()
    {
        return ValueTaskBased_FunctionsInvocation();
    }

    // ========================================================================
    // Multiple suspensions in one method (models a function that does
    // multiple I/O calls: e.g., read from cache, call API, write to DB)
    // ========================================================================

    /// <summary>
    /// Task-returning method with 3 suspension points (typical for a function
    /// that reads config, calls an API, and writes results).
    /// </summary>
    [Benchmark]
    public Task MultipleSuspensions_Task()
    {
        return MultipleSuspensions_Task_Impl();
    }

    /// <summary>
    /// ValueTask-returning equivalent with 3 suspension points.
    /// With runtime-async: one state machine frame, no heap allocations.
    /// </summary>
    [Benchmark]
    public ValueTask MultipleSuspensions_ValueTask()
    {
        return MultipleSuspensions_ValueTask_Impl();
    }

    // ========================================================================
    // Implementations — Single suspension
    // ========================================================================

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task SingleSuspension_Task_Impl()
    {
        await Task.Yield();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async ValueTask SingleSuspension_ValueTask_Impl()
    {
        await Task.Yield();
    }

    // ========================================================================
    // Implementations — Task-based pipeline (current Functions pattern)
    // ========================================================================

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task TaskPipeline_Layer1()
    {
        // Simulates FunctionsApplication.InvokeFunctionAsync
        await Task.Yield();
        await TaskPipeline_Layer2();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task TaskPipeline_Layer2()
    {
        // Simulates OutputBindingsMiddleware
        await Task.Yield();
        await TaskPipeline_Layer3();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task TaskPipeline_Layer3()
    {
        // Simulates user function doing I/O
        await Task.Yield();
    }

    // ========================================================================
    // Implementations — ValueTask-based pipeline (proposed pattern)
    // ========================================================================

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async ValueTask ValueTaskPipeline_Layer1()
    {
        await Task.Yield();
        await ValueTaskPipeline_Layer2();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async ValueTask ValueTaskPipeline_Layer2()
    {
        await Task.Yield();
        await ValueTaskPipeline_Layer3();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async ValueTask ValueTaskPipeline_Layer3()
    {
        await Task.Yield();
    }

    // ========================================================================
    // Implementations — Functions invocation simulation
    // ========================================================================

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task TaskBased_FunctionsInvocation()
    {
        // Layer 1: InvocationHandler (orchestration)
        await TaskBased_MiddlewareChain();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task TaskBased_MiddlewareChain()
    {
        // Layer 2: OutputBindingsMiddleware → calls executor
        await TaskBased_Executor();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task TaskBased_Executor()
    {
        // Layer 3: Executor calls user function that does real I/O
        await TaskBased_UserFunction();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task TaskBased_UserFunction()
    {
        // User function: calls external service
        await Task.Yield();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async ValueTask ValueTaskBased_FunctionsInvocation()
    {
        await ValueTaskBased_MiddlewareChain();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async ValueTask ValueTaskBased_MiddlewareChain()
    {
        await ValueTaskBased_Executor();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async ValueTask ValueTaskBased_Executor()
    {
        await ValueTaskBased_UserFunction();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async ValueTask ValueTaskBased_UserFunction()
    {
        await Task.Yield();
    }

    // ========================================================================
    // Implementations — Multiple suspensions in one method
    // ========================================================================

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task MultipleSuspensions_Task_Impl()
    {
        // Step 1: Read from cache
        await Task.Yield();
        // Step 2: Call downstream API
        await Task.Yield();
        // Step 3: Write to database
        await Task.Yield();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async ValueTask MultipleSuspensions_ValueTask_Impl()
    {
        await Task.Yield();
        await Task.Yield();
        await Task.Yield();
    }
}
