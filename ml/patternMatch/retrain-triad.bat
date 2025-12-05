@echo off
chcp 65001 >nul
echo ========================================
echo 自動重新訓練 Triad 數字辨識模型
echo ========================================
echo.

cd /d "%~dp0"

REM 檢查是否有用戶修正數據
if exist "data\user-corrections\ml-triad-corrections.json" (
    echo 發現用戶修正數據，將合併到訓練數據中...
    echo.
) else (
    echo 未發現用戶修正數據，將使用原始訓練數據...
    echo.
)

REM 執行訓練
echo 開始訓練模型...
python train-triad.py

if %ERRORLEVEL% EQU 0 (
    echo.
    echo ========================================
    echo 訓練完成！
    echo ========================================
    echo.
    echo 請將生成的 ml-triad.txt 文件複製到以下位置：
    echo sources\data\MLTriadNumberRecognition.cs
    echo.
    echo 然後重新編譯程式以應用新的模型。
    echo.
) else (
    echo.
    echo ========================================
    echo 訓練失敗！請檢查錯誤訊息。
    echo ========================================
    echo.
)

pause

