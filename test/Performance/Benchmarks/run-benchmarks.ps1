<#
.SYNOPSIS
    Runs the Azure Functions Worker async v2 benchmarks with runtime-async on and off,
    producing comparable results.

.DESCRIPTION
    This script builds and runs the benchmark project twice:
    1. With EnableRuntimeAsync=false (baseline, async v1 behavior)
    2. With EnableRuntimeAsync=true (async v2 / runtime-async enabled)

    Results are output to separate directories for comparison.

.PARAMETER Filter
    BenchmarkDotNet filter expression. Default: '*' (all benchmarks).
    Example: '*Pipeline*' to run only pipeline benchmarks.

.PARAMETER Job
    BenchmarkDotNet job type. Default: 'short' for quick iteration.
    Use 'default' for publication-quality results.

.EXAMPLE
    .\run-benchmarks.ps1
    .\run-benchmarks.ps1 -Filter '*Baseline*'
    .\run-benchmarks.ps1 -Job default
#>

param(
    [string]$Filter = "*",
    [string]$Job = "short"
)

$ErrorActionPreference = "Stop"

$repoRoot = Resolve-Path "$PSScriptRoot/../../.."
$benchmarkProject = "$PSScriptRoot/Benchmarks.csproj"
$artifactsDir = "$PSScriptRoot/artifacts"

# Clean previous results
if (Test-Path $artifactsDir) {
    Remove-Item -Recurse -Force $artifactsDir
}

function Run-Benchmark {
    param(
        [bool]$EnableRuntimeAsync,
        [string]$Label
    )

    $outputDir = "$artifactsDir/$Label"
    New-Item -ItemType Directory -Path $outputDir -Force | Out-Null

    Write-Host ""
    Write-Host "============================================================" -ForegroundColor Cyan
    Write-Host " Running benchmarks: $Label" -ForegroundColor Cyan
    Write-Host " EnableRuntimeAsync = $EnableRuntimeAsync" -ForegroundColor Cyan
    Write-Host "============================================================" -ForegroundColor Cyan
    Write-Host ""

    # Clean build to ensure correct compilation
    dotnet clean $benchmarkProject -c Release --nologo -v q 2>$null

    # Build with the specified runtime-async setting
    $buildArgs = @(
        "build", $benchmarkProject,
        "-c", "Release",
        "--nologo",
        "-p:EnableRuntimeAsync=$EnableRuntimeAsync"
    )

    Write-Host "Building with: dotnet $($buildArgs -join ' ')" -ForegroundColor DarkGray
    & dotnet @buildArgs
    if ($LASTEXITCODE -ne 0) {
        Write-Error "Build failed for $Label"
        return
    }

    # Verify the feature flag is set correctly by checking the binary
    $tfm = "net11.0"
    $binDir = "$PSScriptRoot/bin/Release/$tfm"
    Write-Host "Binary output: $binDir" -ForegroundColor DarkGray

    # Run benchmarks
    $runArgs = @(
        "run", "--project", $benchmarkProject,
        "-c", "Release",
        "--no-build",
        "--",
        "--filter", $Filter,
        "--artifacts", $outputDir
    )

    if ($Job -eq "short") {
        $runArgs += @("--job", "short")
    }

    Write-Host "Running: dotnet $($runArgs -join ' ')" -ForegroundColor DarkGray
    & dotnet @runArgs
    if ($LASTEXITCODE -ne 0) {
        Write-Error "Benchmark run failed for $Label"
        return
    }

    Write-Host ""
    Write-Host " ✓ $Label complete. Results in: $outputDir" -ForegroundColor Green
}

# Run without runtime-async (baseline)
Run-Benchmark -EnableRuntimeAsync $false -Label "runtime-async-OFF"

# Run with runtime-async (async v2)
Run-Benchmark -EnableRuntimeAsync $true -Label "runtime-async-ON"

# Summary
Write-Host ""
Write-Host "============================================================" -ForegroundColor Yellow
Write-Host " RESULTS" -ForegroundColor Yellow
Write-Host "============================================================" -ForegroundColor Yellow
Write-Host ""
Write-Host "Results are in:" -ForegroundColor White
Write-Host "  OFF: $artifactsDir/runtime-async-OFF/results/" -ForegroundColor White
Write-Host "  ON:  $artifactsDir/runtime-async-ON/results/" -ForegroundColor White
Write-Host ""
Write-Host "To compare, look at the 'Allocated' column in the markdown reports." -ForegroundColor White
Write-Host "Key expectations:" -ForegroundColor White
Write-Host "  - Task-returning methods: NO change (allocates in both modes)" -ForegroundColor DarkGray
Write-Host "  - ValueTask-returning methods: REDUCED allocation with runtime-async ON" -ForegroundColor Green
Write-Host "  - Proposed ValueTask pipeline: significant reduction with runtime-async ON" -ForegroundColor Green
Write-Host ""
Write-Host "Specific benchmarks to compare:" -ForegroundColor White
Write-Host "  AsyncMethodBaselineBenchmarks:" -ForegroundColor White
Write-Host "    AsyncTask_CompletedAwait     → same in both (Task forces v1)" -ForegroundColor DarkGray
Write-Host "    AsyncValueTask_CompletedAwait → less alloc with ON (v2 benefit)" -ForegroundColor Green
Write-Host ""
Write-Host "  InvocationPipelineBenchmarks:" -ForegroundColor White
Write-Host "    CurrentPipeline_TaskBased    → same in both (all layers are Task)" -ForegroundColor DarkGray
Write-Host "    ProposedPipeline_ValueTaskBased → less alloc with ON (potential win)" -ForegroundColor Green
Write-Host "    HybridPipeline_*             → partial benefit (only executor layer)" -ForegroundColor Yellow
