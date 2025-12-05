# 自動重新訓練 Triple Triad 數字識別模型 (PowerShell 版本)
# Encoding: UTF-8

Write-Host "========================================" -ForegroundColor Cyan
Write-Host "自動重新訓練 Triple Triad 數字識別模型" -ForegroundColor Cyan
Write-Host "========================================" -ForegroundColor Cyan
Write-Host ""

# 切換到腳本目錄
$scriptPath = Split-Path -Parent $MyInvocation.MyCommand.Path
if (-not $scriptPath) {
    # 如果無法取得腳本路徑，嘗試從當前目錄尋找
    $scriptPath = Get-Location
}

# 檢查是否在正確的目錄（應該有 train-triad.py）
if (-not (Test-Path (Join-Path $scriptPath "train-triad.py"))) {
    # 嘗試在 FFTriadBuddy\ml\patternMatch 中尋找
    $possiblePath = Join-Path $scriptPath "FFTriadBuddy\ml\patternMatch"
    if (Test-Path $possiblePath) {
        $scriptPath = $possiblePath
    }
}

Set-Location $scriptPath
Write-Host "工作目錄: $scriptPath" -ForegroundColor Gray

# Check if training data files exist
$mainDataFile = "data\ml-triad.json"
$correctionsFile = "data\user-corrections\ml-triad-corrections.json"

$hasMainData = Test-Path $mainDataFile
$hasCorrections = Test-Path $correctionsFile

# 調試信息：顯示檢查的路徑
Write-Host "檢查路徑：" -ForegroundColor Gray
Write-Host "  主數據: $mainDataFile (存在: $hasMainData)" -ForegroundColor Gray
Write-Host "  修正數據: $correctionsFile (存在: $hasCorrections)" -ForegroundColor Gray
Write-Host ""

if (-not $hasMainData -and -not $hasCorrections) {
    Write-Host "========================================" -ForegroundColor Red
    Write-Host "錯誤: 找不到訓練數據！" -ForegroundColor Red
    Write-Host "========================================" -ForegroundColor Red
    Write-Host ""
    Write-Host "找不到訓練數據！" -ForegroundColor Yellow
    Write-Host ""
    Write-Host "說明：" -ForegroundColor Cyan
    Write-Host "  - 主訓練數據 ($mainDataFile) 是可選的，如果沒有也沒關係" -ForegroundColor Gray
    Write-Host "  - 用戶修正數據 ($correctionsFile) 是必需的" -ForegroundColor Gray
    Write-Host ""
    Write-Host "如何獲取訓練數據：" -ForegroundColor Cyan
    Write-Host "  1. 在程式中使用卡片識別功能" -ForegroundColor Gray
    Write-Host "  2. 當識別錯誤時，手動修正數字" -ForegroundColor Gray
    Write-Host "  3. 程式會自動收集修正數據到：" -ForegroundColor Gray
    Write-Host "     $correctionsFile" -ForegroundColor White
    Write-Host "  4. 關閉程式時，數據會自動保存" -ForegroundColor Gray
    Write-Host ""
    Write-Host "請先在程式中修正一些卡片識別錯誤，然後再執行訓練。" -ForegroundColor Yellow
    Write-Host "按任意鍵退出..."
    $null = $Host.UI.RawUI.ReadKey("NoEcho,IncludeKeyDown")
    exit 1
}

# 顯示找到的數據文件
if ($hasMainData) {
    $fileInfo = Get-Item $mainDataFile
    $fileSize = [math]::Round($fileInfo.Length / 1KB, 2)
    $msg = "找到主訓練數據文件 (" + $fileSize.ToString() + " KB)"
    Write-Host $msg -ForegroundColor Green
}

if ($hasCorrections) {
    $fileInfo = Get-Item $correctionsFile
    $fileSize = [math]::Round($fileInfo.Length / 1KB, 2)
    $msg = "找到用戶修正數據 (" + $fileSize.ToString() + " KB)"
    Write-Host $msg -ForegroundColor Green
    if ($hasMainData) {
        Write-Host "將合併兩個數據集進行訓練..." -ForegroundColor Gray
    } else {
        Write-Host "將使用用戶修正數據作為訓練數據..." -ForegroundColor Gray
    }
} else {
    Write-Host "未找到用戶修正數據，僅使用主訓練數據。" -ForegroundColor Gray
}

Write-Host ""

# 檢查 Python 是否可用
try {
    $pythonVersion = python --version 2>&1
    Write-Host "Python 版本: $pythonVersion" -ForegroundColor Gray
} catch {
    Write-Host "錯誤: 找不到 Python！請確保已安裝 Python 並在 PATH 中。" -ForegroundColor Red
    Write-Host "按任意鍵退出..."
    $null = $Host.UI.RawUI.ReadKey("NoEcho,IncludeKeyDown")
    exit 1
}

# 檢查並安裝依賴
Write-Host "檢查 Python 依賴..." -ForegroundColor Cyan
$requirementsFile = "requirements.txt"
if (Test-Path $requirementsFile) {
    Write-Host "找到 requirements.txt，檢查依賴..." -ForegroundColor Gray
    
    # 嘗試導入 tensorflow 檢查是否已安裝
    $checkResult = python -c "import tensorflow; import numpy; import tqdm" 2>&1
    if ($LASTEXITCODE -ne 0) {
        Write-Host "檢測到缺少 Python 依賴。" -ForegroundColor Yellow
        Write-Host "正在從 requirements.txt 安裝依賴..." -ForegroundColor Cyan
        Write-Host ""
        
        python -m pip install --upgrade pip 2>&1 | Out-Null
        python -m pip install -r $requirementsFile
        
        if ($LASTEXITCODE -ne 0) {
            Write-Host ""
            Write-Host "錯誤: 安裝依賴失敗！" -ForegroundColor Red
            Write-Host "請手動安裝: pip install -r requirements.txt" -ForegroundColor Yellow
            Write-Host "按任意鍵退出..."
            $null = $Host.UI.RawUI.ReadKey("NoEcho,IncludeKeyDown")
            exit 1
        }
        
        Write-Host ""
        Write-Host "依賴安裝成功！" -ForegroundColor Green
        Write-Host ""
    } else {
        Write-Host "所有依賴已安裝。" -ForegroundColor Green
        Write-Host ""
    }
} else {
    Write-Host "警告: 找不到 requirements.txt。跳過依賴檢查。" -ForegroundColor Yellow
    Write-Host ""
}

# 提取現有權重用於增量學習
Write-Host "從 MLClassifierTriadDigit.cs 提取現有權重..." -ForegroundColor Cyan
python extract_weights.py
if ($LASTEXITCODE -eq 0) {
    Write-Host "現有權重提取成功！" -ForegroundColor Green
    Write-Host "將從現有權重繼續訓練（增量學習）" -ForegroundColor Gray
} else {
    Write-Host "未找到現有權重或提取失敗。" -ForegroundColor Yellow
    Write-Host "將從頭開始訓練。" -ForegroundColor Gray
}
Write-Host ""

# 執行訓練
Write-Host "開始模型訓練..." -ForegroundColor Cyan
Write-Host ""

$startTime = Get-Date
python train-triad.py
$exitCode = $LASTEXITCODE
$endTime = Get-Date
$duration = $endTime - $startTime

Write-Host ""

if ($exitCode -eq 0) {
    Write-Host "========================================" -ForegroundColor Green
    Write-Host "訓練完成！" -ForegroundColor Green
    Write-Host "========================================" -ForegroundColor Green
    Write-Host ""
    Write-Host "訓練耗時: $($duration.ToString('mm\:ss'))" -ForegroundColor Gray
    Write-Host ""
    
    # 檢查是否生成了 ml-triad.txt 並自動應用
    $trainedModelFile = "data\ml-triad.txt"
    if (Test-Path $trainedModelFile) {
        Write-Host "訓練好的模型已保存至: $trainedModelFile" -ForegroundColor Green
        Write-Host ""
        
        # 自動應用訓練好的模型
        Write-Host "正在將訓練好的模型應用到 MLClassifierTriadDigit.cs..." -ForegroundColor Cyan
        Write-Host ""
        
        # 路徑
        $targetFile = Join-Path $scriptPath "..\..\sources\vision\MLClassifierTriadDigit.cs"
        $backupDir = Join-Path $scriptPath "backups"
        $backupFile = Join-Path $backupDir "MLClassifierTriadDigit_$(Get-Date -Format 'yyyyMMdd_HHmmss').cs"
        
        # 檢查目標文件是否存在
        if (Test-Path $targetFile) {
            # 創建備份目錄
            if (-not (Test-Path $backupDir)) {
                New-Item -ItemType Directory -Path $backupDir | Out-Null
            }
            
            # 備份當前文件
            Write-Host "正在備份當前的 MLClassifierTriadDigit.cs..." -ForegroundColor Gray
            Copy-Item $targetFile $backupFile
            Write-Host "備份已保存至: $backupFile" -ForegroundColor Gray
            Write-Host ""
            
            # 讀取訓練好的模型權重
            Write-Host "正在讀取訓練好的模型權重..." -ForegroundColor Gray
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
            
            # 讀取目標文件
            Write-Host "正在更新 MLClassifierTriadDigit.cs..." -ForegroundColor Gray
            $targetContent = Get-Content $targetFile -Raw
            
            # 讀取當前權重用於比較
            $currentWeightsMatch = [regex]::Match($targetContent, '(?s)Layer0W = new float\[\]\{([^}]+)\}')
            $currentFirstWeight = ""
            if ($currentWeightsMatch.Success) {
                $currentFirstWeight = ($currentWeightsMatch.Groups[1].Value -split ',')[0].Trim().TrimEnd('f')
            }
            
            # 先清理多餘的結束括號
            # 匹配整個方法，移除方法結束後多餘的 }
            $targetContent = $targetContent -replace '(?s)(public void InitializeModel\(\)\s*\{[^}]*Layer1B = new float\[\][^}]*\};\s*)\}(\s*\})+', '$1}'
            
            # 替換 InitializeModel 方法內容
            # 匹配從 "public void InitializeModel()" 到方法結束的整個方法體
            # 使用更精確的模式：匹配方法簽名、註釋、所有權重數據，直到方法結束的 }
            $pattern = '(?s)(public void InitializeModel\(\)\s*\{)\s*// AUTO GENERATED.*?Layer1B = new float\[\].*?\};\s*(\n\s*)\}'
            $replacement = "`$1`r`n$newWeightsContent`r`n        }"
            
            $newContent = $targetContent -replace $pattern, $replacement
            
            # 如果替換失敗，嘗試更簡單的模式
            if ($newContent -eq $targetContent) {
                Write-Host "警告: 模式匹配失敗，嘗試更簡單的模式..." -ForegroundColor Yellow
                # 嘗試匹配方法簽名到第一個 } 之間的所有內容
                $pattern2 = '(?s)(public void InitializeModel\(\)\s*\{)\s*// AUTO GENERATED.*?Layer1B = new float\[\].*?\};\s*\}'
                $replacement2 = "`$1`r`n$newWeightsContent`r`n        }"
                $newContent = $targetContent -replace $pattern2, $replacement2
            }
            
            # 驗證權重是否真的更新了
            $newWeightsMatch = [regex]::Match($newContent, '(?s)Layer0W = new float\[\]\{([^}]+)\}')
            $newFirstWeight = ""
            if ($newWeightsMatch.Success) {
                $newFirstWeight = ($newWeightsMatch.Groups[1].Value -split ',')[0].Trim().TrimEnd('f')
            }
            
            if ($currentFirstWeight -and $newFirstWeight) {
                if ($currentFirstWeight -ne $newFirstWeight) {
                    Write-Host "權重已更新: 第一個權重從 $currentFirstWeight 變更為 $newFirstWeight" -ForegroundColor Green
                } else {
                    Write-Host "警告: 權重似乎未變更（第一個權重: $newFirstWeight）" -ForegroundColor Yellow
                    Write-Host "這可能表示模型沒有從新數據中學到顯著的改進。" -ForegroundColor Yellow
                }
            }
            
            # 確保文件末尾只有一個 }
            # 移除方法結束後可能存在的多餘 }
            $newContent = $newContent -replace '(?s)(public void InitializeModel\(\)\s*\{[^}]*Layer1B = new float\[\][^}]*\};\s*\}\s*)(\s*\})+', '$1'
            
            # 寫入更新後的文件
            $newContent | Out-File -FilePath $targetFile -Encoding UTF8 -NoNewline
            
            Write-Host ""
            Write-Host "========================================" -ForegroundColor Green
            Write-Host "模型應用成功！" -ForegroundColor Green
            Write-Host "========================================" -ForegroundColor Green
            Write-Host ""
            Write-Host "備份已保存至: $backupFile" -ForegroundColor Gray
            Write-Host ""
            Write-Host "下一步: 重新編譯程式以應用新模型。" -ForegroundColor Yellow
            Write-Host ""
        } else {
            Write-Host "警告: 找不到目標文件: $targetFile" -ForegroundColor Yellow
            Write-Host "請手動複製 ml-triad.txt 到 MLClassifierTriadDigit.cs" -ForegroundColor Yellow
            Write-Host ""
        }
    } else {
        Write-Host "警告: 未生成 ml-triad.txt！" -ForegroundColor Yellow
        Write-Host ""
    }
} else {
    Write-Host "========================================" -ForegroundColor Red
    Write-Host "訓練失敗！請檢查錯誤訊息。" -ForegroundColor Red
    Write-Host "========================================" -ForegroundColor Red
    Write-Host ""
    Write-Host "錯誤代碼: $exitCode" -ForegroundColor Red
    Write-Host ""
}

Write-Host "按任意鍵退出..."
$null = $Host.UI.RawUI.ReadKey("NoEcho,IncludeKeyDown")
