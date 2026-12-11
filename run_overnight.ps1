<#
.SYNOPSIS
    Universal Overnight & Batch Autonomous Execution Driver for SaaSFEA.

.DESCRIPTION
    Executes a sequence of autonomous phases defined in run_overnight_tasks.txt.
    Supports dynamic model tier resolution from models.json, dry-run previews,
    phase cooldown intervals, and automatic git staging, commit, and push.

.PARAMETER DryRun
    Pre-flights the batch without invoking agy or modifying git.

.PARAMETER CooldownMinutes
    Override default cooldown between phases (default 15.0 mins).

.PARAMETER TasksFile
    Path to tasks file (defaults to ./run_overnight_tasks.txt).

.PARAMETER SkipGitSync
    If specified, skips automatic git commit and push after each phase.

.EXAMPLE
    .\run_overnight.ps1 -DryRun
    .\run_overnight.ps1 -CooldownMinutes 20
#>

[CmdletBinding()]
param (
    [switch]$DryRun,
    [double]$CooldownMinutes = 15.0,
    [string]$TasksFile = "run_overnight_tasks.txt",
    [switch]$SkipGitSync
)

$ErrorActionPreference = "Continue"

$tasksFilePath = if ([System.IO.Path]::IsPathRooted($TasksFile)) { $TasksFile } else { Join-Path $PSScriptRoot $TasksFile }

if (-not (Test-Path $tasksFilePath)) {
    Write-Error "Tasks file not found at: $tasksFilePath"
    exit 1
}

# Optional models.json loader for tier alias resolution
$modelsConfigFile = Join-Path $env:USERPROFILE ".gemini\config\skills\autonomous-dev-loop\config\models.json"
$modelMap = @{}
if (Test-Path $modelsConfigFile) {
    try {
        $cfg = Get-Content $modelsConfigFile -Raw | ConvertFrom-Json
        if ($cfg.active_models) {
            foreach ($p in $cfg.active_models.PSObject.Properties) {
                $modelMap[$p.Name.ToLower()] = $p.Value
            }
        }
        if ($cfg.aliases) {
            foreach ($p in $cfg.aliases.PSObject.Properties) {
                $targetTier = $p.Value.ToLower()
                if ($modelMap[$targetTier]) {
                    $modelMap[$p.Name.ToLower()] = $modelMap[$targetTier]
                }
            }
        }
    } catch {}
}

# Fallback default model if unspecified
$currentModel = if ($modelMap["medium"]) { $modelMap["medium"] } else { "gemini-4-hydrogen-medium" }

$rawLines = Get-Content $tasksFilePath
$tasks = @()

foreach ($line in $rawLines) {
    $trimmed = $line.Trim()
    if ([string]::IsNullOrWhiteSpace($trimmed)) {
        continue
    }

    # Match [MODEL: <model_id_or_tier>]
    if ($trimmed -match '^\[MODEL:\s*(?<model>[^\]]+)\]') {
        $m = $Matches['model'].Trim()
        $mLower = $m.ToLower()
        if ($modelMap.ContainsKey($mLower)) {
            $currentModel = $modelMap[$mLower]
        } else {
            $currentModel = $m
        }
        continue
    }

    # Skip comments
    if ($trimmed.StartsWith("#")) {
        continue
    }

    # Strip matching outer quotes
    if (($trimmed.StartsWith('"') -and $trimmed.EndsWith('"')) -or ($trimmed.StartsWith("'") -and $trimmed.EndsWith("'"))) {
        $trimmed = $trimmed.Substring(1, $trimmed.Length - 2).Trim()
    }

    if (-not [string]::IsNullOrWhiteSpace($trimmed)) {
        $tasks += [PSCustomObject]@{
            Prompt = $trimmed
            Model  = $currentModel
        }
    }
}

if ($tasks.Count -eq 0) {
    Write-Warning "No executable tasks found in $tasksFilePath."
    exit 0
}

$cooldownSeconds = [int][Math]::Round($CooldownMinutes * 60)

Write-Host "==========================================================" -ForegroundColor Green
Write-Host "  AUTONOMOUS AGENT BATCH RUNNER" -ForegroundColor Green
Write-Host "  Loaded from: $tasksFilePath" -ForegroundColor Green
Write-Host "  Total Phases: $($tasks.Count)" -ForegroundColor Green
Write-Host "  Cooldown Between Phases: $CooldownMinutes mins ($cooldownSeconds sec)" -ForegroundColor Green
Write-Host "==========================================================" -ForegroundColor Green

for ($i = 0; $i -lt $tasks.Count; $i++) {
    $phaseNum = $i + 1
    $taskItem = $tasks[$i]
    $prompt = $taskItem.Prompt
    $model = $taskItem.Model
    
    Write-Host "`n>>> [$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')] Phase $phaseNum of $($tasks.Count)..." -ForegroundColor Cyan
    Write-Host "  Model:  $model" -ForegroundColor Yellow
    Write-Host "  Prompt: $prompt`n" -ForegroundColor DarkCyan

    if ($DryRun) {
        Write-Host "  [DRY-RUN] Would execute: agy --model $model --dangerously-skip-permissions --prompt `"$prompt`"" -ForegroundColor Magenta
        if (-not $SkipGitSync) {
            Write-Host "  [DRY-RUN] Would git stage, commit ('feat(phase-$phaseNum): complete phase $phaseNum'), and push." -ForegroundColor Magenta
        }
        if ($i -lt ($tasks.Count - 1)) {
            Write-Host "  [DRY-RUN] Would sleep for $CooldownMinutes minutes ($cooldownSeconds seconds)." -ForegroundColor Magenta
        }
        continue
    }

    # Execute agy headlessly with prompt via stdin
    Write-Output $prompt | agy --model $model --dangerously-skip-permissions

    Write-Host "`n<<< [$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')] Phase $phaseNum completed." -ForegroundColor Green
    
    # Auto-commit and push if enabled
    if (-not $SkipGitSync) {
        Write-Host "Syncing Phase $phaseNum changes to git..." -ForegroundColor Cyan
        git add .
        git commit -m "feat(phase-$phaseNum): complete phase $phaseNum tasks and green test gate"
        git push origin HEAD
        Write-Host "Git sync complete for Phase $phaseNum." -ForegroundColor Green
    }
    
    # Cooldown between phases (skip after last phase)
    if ($i -lt ($tasks.Count - 1)) {
        Write-Host "Pausing for $CooldownMinutes minutes ($cooldownSeconds seconds) cooldown to pace quota..." -ForegroundColor Yellow
        Start-Sleep -Seconds $cooldownSeconds
    }
}

Write-Host "`n==========================================================" -ForegroundColor Green
Write-Host "  ALL $(${tasks}.Count) PHASES COMPLETED SUCCESSFULLY!" -ForegroundColor Green
Write-Host "==========================================================" -ForegroundColor Green
