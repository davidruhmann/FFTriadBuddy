# Apply trained model to MLClassifierTriadDigit.cs with automatic backup
# Encoding: UTF-8

Write-Host "========================================" -ForegroundColor Cyan
Write-Host "Apply Trained Model to MLClassifierTriadDigit.cs" -ForegroundColor Cyan
Write-Host "========================================" -ForegroundColor Cyan
Write-Host ""

# Get script directory
$scriptPath = Split-Path -Parent $MyInvocation.MyCommand.Path
if (-not $scriptPath) {
    $scriptPath = Get-Location
}

# Paths
$trainedModelFile = Join-Path $scriptPath "data\ml-triad.txt"
$targetFile = Join-Path $scriptPath "..\..\sources\vision\MLClassifierTriadDigit.cs"
$backupDir = Join-Path $scriptPath "backups"
$backupFile = Join-Path $backupDir "MLClassifierTriadDigit_$(Get-Date -Format 'yyyyMMdd_HHmmss').cs"

# Check if trained model file exists
if (-not (Test-Path $trainedModelFile)) {
    Write-Host "Error: Trained model file not found!" -ForegroundColor Red
    Write-Host "Expected: $trainedModelFile" -ForegroundColor Yellow
    Write-Host ""
    Write-Host "Please run retrain-triad.ps1 first to train the model." -ForegroundColor Yellow
    Write-Host "Press any key to exit..."
    $null = $Host.UI.RawUI.ReadKey("NoEcho,IncludeKeyDown")
    exit 1
}

# Check if target file exists
if (-not (Test-Path $targetFile)) {
    Write-Host "Error: Target file not found!" -ForegroundColor Red
    Write-Host "Expected: $targetFile" -ForegroundColor Yellow
    Write-Host ""
    Write-Host "Press any key to exit..."
    $null = $Host.UI.RawUI.ReadKey("NoEcho,IncludeKeyDown")
    exit 1
}

# Create backup directory
if (-not (Test-Path $backupDir)) {
    New-Item -ItemType Directory -Path $backupDir | Out-Null
    Write-Host "Created backup directory: $backupDir" -ForegroundColor Gray
}

# Backup current file
Write-Host "Backing up current MLClassifierTriadDigit.cs..." -ForegroundColor Cyan
Copy-Item $targetFile $backupFile
Write-Host "Backup saved to: $backupFile" -ForegroundColor Green
Write-Host ""

# Read trained model weights
Write-Host "Reading trained model weights..." -ForegroundColor Cyan
$trainedWeights = Get-Content $trainedModelFile -Raw

# Add proper indentation
$lines = $trainedWeights -split "`r?`n"
$indentedLines = @()
foreach ($line in $lines) {
    if ($line -match "^(Layer\d+[WB] = new float\[\])") {
        $indentedLines += "            $line"
    } elseif ($line -match "^\s*};") {
        $indentedLines += "            $line"
    } elseif ($line.Trim() -ne "") {
        $indentedLines += "            $line"
    }
}

$newWeightsContent = "            // AUTO GENERATED, see: ml/PatternMatch/ for details`r`n" + ($indentedLines -join "`r`n")

# Read target file
Write-Host "Updating MLClassifierTriadDigit.cs..." -ForegroundColor Cyan
$targetContent = Get-Content $targetFile -Raw

# Replace InitializeModel method content
$pattern = '(?s)(public void InitializeModel\(\)\s*\{\s*// AUTO GENERATED.*?Layer1B = new float\[\].*?\};)'
$replacement = "public void InitializeModel()`r`n        {`r`n$newWeightsContent`r`n        }"

$newContent = $targetContent -replace $pattern, $replacement

# Write updated file
$newContent | Out-File -FilePath $targetFile -Encoding UTF8 -NoNewline

Write-Host ""
Write-Host "========================================" -ForegroundColor Green
Write-Host "Model applied successfully!" -ForegroundColor Green
Write-Host "========================================" -ForegroundColor Green
Write-Host ""
Write-Host "Backup saved to: $backupFile" -ForegroundColor Gray
Write-Host ""
Write-Host "Please recompile the program to apply the new model." -ForegroundColor Yellow
Write-Host ""
Write-Host "Press any key to exit..."
$null = $Host.UI.RawUI.ReadKey("NoEcho,IncludeKeyDown")

