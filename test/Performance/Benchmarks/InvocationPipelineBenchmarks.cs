// Copyright (c) .NET Foundation. All rights reserved.
// Licensed under the MIT License. See License.txt in the project root for license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace Microsoft.Azure.Functions.Worker.Benchmarks;

/// <summary>
/// Simulates the Azure Functions worker invocation pipeline with two variants:
/// 1. Current: Task-based pipeline (FunctionExecutionDelegate returns Task)
/// 2. Proposed: ValueTask-based pipeline
///
/// This demonstrates the "potential" benefit if the worker pipeline were refactored
/// from Task to ValueTask, enabling runtime-async to eliminate state machine allocations.
///
/// The pipeline structure mirrors the real worker:
///   InvocationHandler → FunctionsApplication → Middleware → Executor → UserFunction
/// </summary>
[MemoryDiagnoser]
[ShortRunJob]
public class InvocationPipelineBenchmarks
{
    // Simulated function context (lightweight stand-in)
    private object _context = null!;

    [GlobalSetup]
    public void Setup()
    {
        _context = new object();
    }

    // ========================================================================
    // Current pipeline: all Task-based (represents today's worker)
    // ========================================================================

    /// <summary>
    /// Simulates the current worker invocation pipeline where every layer is async Task.
    /// With runtime-async: still allocates at every layer (Task forces v1 path).
    /// </summary>
    [Benchmark(Baseline = true)]
    public Task CurrentPipeline_TaskBased()
    {
        return TaskBased_InvocationHandler(_context);
    }

    /// <summary>
    /// Simulates the current pipeline but the user function is synchronous (most common pattern).
    /// The executor is the one ValueTask method that exists today.
    /// </summary>
    [Benchmark]
    public Task CurrentPipeline_SyncUserFunction()
    {
        return TaskBased_InvocationHandler_SyncFunction(_context);
    }

    // ========================================================================
    // Proposed pipeline: ValueTask-based (shows potential after refactoring)
    // ========================================================================

    /// <summary>
    /// Simulates a refactored pipeline where all layers return ValueTask.
    /// With runtime-async: zero allocations for the entire chain when user function is sync.
    /// </summary>
    [Benchmark]
    public ValueTask ProposedPipeline_ValueTaskBased()
    {
        return ValueTaskBased_InvocationHandler(_context);
    }

    /// <summary>
    /// Simulates the proposed pipeline with an async user function.
    /// With runtime-async: still zero allocations if the async function completes synchronously.
    /// </summary>
    [Benchmark]
    public ValueTask ProposedPipeline_AsyncUserFunction()
    {
        return ValueTaskBased_InvocationHandler_AsyncFunction(_context);
    }

    // ========================================================================
    // Hybrid: current Task-based outer layers + ValueTask executor (today's reality)
    // This shows the limited benefit of DefaultFunctionExecutor being ValueTask
    // when the caller immediately does .AsTask().
    // ========================================================================

    /// <summary>
    /// Represents today's actual pattern: Task-based middleware calling a ValueTask executor
    /// that gets converted back to Task via the middleware delegate signature.
    /// </summary>
    [Benchmark]
    public Task HybridPipeline_ValueTaskExecutorInTaskMiddleware()
    {
        return Hybrid_InvocationHandler(_context);
    }

    // ========================================================================
    // Current Task-based pipeline implementation
    // ========================================================================

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task TaskBased_InvocationHandler(object context)
    {
        // Mirrors InvocationHandler.InvokeAsync
        await TaskBased_FunctionsApplication(context);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task TaskBased_FunctionsApplication(object context)
    {
        // Mirrors FunctionsApplication.InvokeFunctionAsync
        await TaskBased_OutputBindingsMiddleware(context);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task TaskBased_OutputBindingsMiddleware(object context)
    {
        // Mirrors OutputBindingsMiddleware.Invoke → calls next (executor)
        await TaskBased_FunctionExecutor(context);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task TaskBased_FunctionExecutor(object context)
    {
        // Mirrors DefaultFunctionExecutor.ExecuteAsync (currently ValueTask, but called from Task delegate)
        await TaskBased_UserFunction(context);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task TaskBased_UserFunction(object context)
    {
        // Simulates an async user function doing trivial async work
        await Task.CompletedTask;
    }

    // --- Variant with sync user function ---

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task TaskBased_InvocationHandler_SyncFunction(object context)
    {
        await TaskBased_FunctionsApplication_SyncFunction(context);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task TaskBased_FunctionsApplication_SyncFunction(object context)
    {
        await TaskBased_OutputBindingsMiddleware_SyncFunction(context);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task TaskBased_OutputBindingsMiddleware_SyncFunction(object context)
    {
        await TaskBased_FunctionExecutor_SyncFunction(context);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task TaskBased_FunctionExecutor_SyncFunction(object context)
    {
        // Sync user function: just returns a value, no async
        _ = SyncUserFunction(context);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int SyncUserFunction(object context)
    {
        return 42;
    }

    // ========================================================================
    // Proposed ValueTask-based pipeline implementation
    // ========================================================================

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async ValueTask ValueTaskBased_InvocationHandler(object context)
    {
        await ValueTaskBased_FunctionsApplication(context);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async ValueTask ValueTaskBased_FunctionsApplication(object context)
    {
        await ValueTaskBased_OutputBindingsMiddleware(context);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async ValueTask ValueTaskBased_OutputBindingsMiddleware(object context)
    {
        await ValueTaskBased_FunctionExecutor(context);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async ValueTask ValueTaskBased_FunctionExecutor(object context)
    {
        // Sync user function - no actual async work
        _ = SyncUserFunction(context);
    }

    // --- Variant with async user function ---

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async ValueTask ValueTaskBased_InvocationHandler_AsyncFunction(object context)
    {
        await ValueTaskBased_FunctionsApplication_AsyncFunction(context);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async ValueTask ValueTaskBased_FunctionsApplication_AsyncFunction(object context)
    {
        await ValueTaskBased_OutputBindingsMiddleware_AsyncFunction(context);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async ValueTask ValueTaskBased_OutputBindingsMiddleware_AsyncFunction(object context)
    {
        await ValueTaskBased_FunctionExecutor_AsyncFunction(context);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async ValueTask ValueTaskBased_FunctionExecutor_AsyncFunction(object context)
    {
        await AsyncUserFunction(context);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async ValueTask AsyncUserFunction(object context)
    {
        await Task.CompletedTask;
    }

    // ========================================================================
    // Hybrid pipeline: Task outer layers + ValueTask executor (today's reality)
    // ========================================================================

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task Hybrid_InvocationHandler(object context)
    {
        await Hybrid_FunctionsApplication(context);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task Hybrid_FunctionsApplication(object context)
    {
        // The middleware delegate returns Task, but internally the executor is ValueTask.
        // This is what happens today: the ValueTask benefit is lost via .AsTask() or await in Task method.
        await Hybrid_MiddlewareThatCallsValueTaskExecutor(context);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task Hybrid_MiddlewareThatCallsValueTaskExecutor(object context)
    {
        // This mirrors the real pattern: FunctionExecutionMiddleware calls
        // _functionExecutor.ExecuteAsync(context) which returns ValueTask,
        // but the middleware itself must return Task (delegate signature).
        await Hybrid_ValueTaskExecutor(context);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async ValueTask Hybrid_ValueTaskExecutor(object context)
    {
        // This is the one real ValueTask method (DefaultFunctionExecutor.ExecuteAsync)
        _ = SyncUserFunction(context);
    }
}
