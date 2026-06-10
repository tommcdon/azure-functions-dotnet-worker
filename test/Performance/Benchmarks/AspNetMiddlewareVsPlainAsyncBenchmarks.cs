// Copyright (c) .NET Foundation. All rights reserved.
// Licensed under the MIT License. See License.txt in the project root for license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Microsoft.Azure.Functions.Worker.Benchmarks;

/// <summary>
/// Compares ASP.NET Core middleware pipeline (Task-based RequestDelegate) vs.
/// plain async method chains (Task and ValueTask variants).
///
/// Key insight: ASP.NET middleware uses `RequestDelegate` = `Func&lt;HttpContext, Task&gt;`
/// which forces Task return type. Runtime-async (v2) cannot avoid state machine allocation
/// for Task-returning methods — only ValueTask benefits.
///
/// This benchmark proves whether the ASP.NET middleware design limits async v2 benefits
/// and quantifies the throughput difference vs. a ValueTask-based pipeline.
/// </summary>
[MemoryDiagnoser]
[ShortRunJob]
public class AspNetMiddlewareVsPlainAsyncBenchmarks
{
    private RequestDelegate _aspnetPipeline = null!;
    private DefaultHttpContext _httpContext = null!;

    [Params(100, 1000)]
    public int Concurrency { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        // Build a real ASP.NET Core middleware pipeline: 3 middleware + terminal handler
        var builder = new ApplicationBuilder(null!);

        // Middleware 1: simulates auth/logging
        builder.Use(async (context, next) =>
        {
            await Task.Yield(); // simulate async auth check
            await next(context);
        });

        // Middleware 2: simulates output bindings / telemetry
        builder.Use(async (context, next) =>
        {
            await Task.Yield(); // simulate async telemetry write
            await next(context);
        });

        // Middleware 3: simulates exception handling
        builder.Use(async (context, next) =>
        {
            await Task.Yield(); // simulate async setup
            await next(context);
        });

        // Terminal handler: simulates user function doing I/O
        builder.Run(async context =>
        {
            await Task.Yield(); // simulate DB/HTTP call
        });

        _aspnetPipeline = builder.Build();
        _httpContext = new DefaultHttpContext();
    }

    // ========================================================================
    // ASP.NET Core middleware pipeline (real RequestDelegate chain)
    // RequestDelegate = Task(HttpContext) — ALWAYS Task, never ValueTask
    // ========================================================================

    /// <summary>
    /// N concurrent requests through real ASP.NET Core middleware pipeline.
    /// 4 layers × N requests = 4N state machine allocations (Task-based, v1 forced).
    /// </summary>
    [Benchmark(Baseline = true)]
    public Task AspNet_Middleware_Pipeline()
    {
        var tasks = new Task[Concurrency];
        for (int i = 0; i < Concurrency; i++)
        {
            tasks[i] = _aspnetPipeline(new DefaultHttpContext());
        }
        return Task.WhenAll(tasks);
    }

    // ========================================================================
    // Plain async Task chain (mirrors ASP.NET pattern but without framework)
    // Same Task return type constraint — directly comparable to ASP.NET
    // ========================================================================

    /// <summary>
    /// N concurrent requests through plain Task-based async chain (no framework).
    /// Same call depth and suspension pattern as ASP.NET variant.
    /// Isolates framework overhead from async machinery.
    /// </summary>
    [Benchmark]
    public Task Plain_Task_Pipeline()
    {
        var tasks = new Task[Concurrency];
        for (int i = 0; i < Concurrency; i++)
        {
            tasks[i] = PlainTask_Layer1();
        }
        return Task.WhenAll(tasks);
    }

    // ========================================================================
    // Plain async ValueTask chain (the "what if we redesigned it" scenario)
    // This is where runtime-async should shine
    // ========================================================================

    /// <summary>
    /// N concurrent requests through ValueTask-based async chain.
    /// With runtime-async ON: state machines stay on stack → max throughput.
    /// This represents "what if ASP.NET / Functions used ValueTask throughout?"
    /// </summary>
    [Benchmark]
    public Task Plain_ValueTask_Pipeline()
    {
        var tasks = new Task[Concurrency];
        for (int i = 0; i < Concurrency; i++)
        {
            tasks[i] = PlainValueTask_Layer1().AsTask();
        }
        return Task.WhenAll(tasks);
    }

    // ========================================================================
    // Implementations — Plain Task pipeline (same structure as ASP.NET)
    // ========================================================================

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task PlainTask_Layer1()
    {
        await Task.Yield(); // auth middleware equivalent
        await PlainTask_Layer2();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task PlainTask_Layer2()
    {
        await Task.Yield(); // telemetry middleware equivalent
        await PlainTask_Layer3();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task PlainTask_Layer3()
    {
        await Task.Yield(); // exception handling equivalent
        await PlainTask_Terminal();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task PlainTask_Terminal()
    {
        await Task.Yield(); // user function I/O
    }

    // ========================================================================
    // Implementations — Plain ValueTask pipeline (proposed redesign)
    // ========================================================================

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async ValueTask PlainValueTask_Layer1()
    {
        await Task.Yield();
        await PlainValueTask_Layer2();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async ValueTask PlainValueTask_Layer2()
    {
        await Task.Yield();
        await PlainValueTask_Layer3();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async ValueTask PlainValueTask_Layer3()
    {
        await Task.Yield();
        await PlainValueTask_Terminal();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async ValueTask PlainValueTask_Terminal()
    {
        await Task.Yield();
    }
}
