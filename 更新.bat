@echo off
chcp 65001 >nul
setlocal
rem 統合ネームラベル：最新コードを取得 → exe をビルド → GitHub リリースへ公開（gh があれば）
set "ROOT=%~dp0"
set "APPDIR=%ROOT%統合ネームラベル"
set "EXE=%APPDIR%\統合ネームラベル.exe"
set "PS1=%APPDIR%\ソース\ビルド.ps1"
set "REPO=afm11o77u-png/togo-name-label"

echo ============================================
echo  統合ネームラベル 更新（取得 → ビルド → 公開）
echo ============================================
echo.

if not exist "%PS1%" (
  echo [失敗] ビルド.ps1 が見つかりません: "%PS1%"
  echo ZIP を展開したフォルダーの中で 更新.bat を実行してください。
  goto :fail
)

rem (a) Git のフォルダーなら最新コードを取得（Git のフォルダーでなければ飛ばす）
if not exist "%ROOT%.git" (
  echo Git のフォルダーではないため、最新コードの取得は行いません。
  echo.
  goto :backup
)
where git >nul 2>nul
if errorlevel 1 (
  echo [失敗] git が見つかりません。Git for Windows を入れてから、もう一度実行してください。
  echo https://git-scm.com/download/win
  goto :failplain
)
echo 最新のコードを GitHub から取得します...
git -C "%ROOT%." pull --ff-only
if errorlevel 1 (
  echo [失敗] 最新コードの取得^(git pull^)に失敗しました。上のメッセージを確認してください。
  echo インターネット接続や、手元で変更したファイルがないかを確認してください。
  goto :failplain
)
echo.

:backup
rem (b) 既存 exe を日時付きでバックアップ
if exist "%EXE%" (
  powershell -NoProfile -ExecutionPolicy Bypass -Command "$d=Join-Path $env:APPDIR 'バックアップ'; New-Item -ItemType Directory -Force -Path $d | Out-Null; $n='統合ネームラベル_'+(Get-Date -Format 'yyyyMMdd_HHmmss')+'.exe'; Copy-Item -LiteralPath $env:EXE -Destination (Join-Path $d $n); Write-Host ('バックアップ: '+(Join-Path $d $n))"
  if errorlevel 1 (
    echo [失敗] 既存 exe のバックアップに失敗しました。
    goto :fail
  )
) else (
  echo 既存の exe がないため、バックアップは作成しません。
)
echo.

echo ビルドを開始します（NuGet 復元を含みます。初回はインターネット接続が必要です）...
powershell -NoProfile -ExecutionPolicy Bypass -File "%PS1%"
if errorlevel 1 goto :fail

echo.
echo ビルドが完了しました。
echo 出力先: "%EXE%"
echo.

rem ビルドした exe の版を読む（タグに使う）
set "VER="
for /f "usebackq delims=" %%V in (`powershell -NoProfile -ExecutionPolicy Bypass -Command "[System.Reflection.AssemblyName]::GetAssemblyName($env:EXE).Version.ToString(3)"`) do set "VER=%%V"

rem (c) GitHub リリースへ公開
if "%VER%"=="" goto :nover
if "%VER%"=="0.0.0" goto :nover
where gh >nul 2>nul
if errorlevel 1 goto :nogh
gh auth status >nul 2>nul
if errorlevel 1 goto :noauth

echo GitHub のリリース v%VER% を作って exe を公開します...
set "ASSET=%TEMP%\togo-name-label.exe"
copy /y "%EXE%" "%ASSET%" >nul
if errorlevel 1 goto :pubfail
gh release create "v%VER%" "%ASSET%" --repo %REPO% --title "v%VER%" --notes "Auto build v%VER%" --latest
if errorlevel 1 (
  del "%ASSET%" >nul 2>nul
  goto :pubfail
)
del "%ASSET%" >nul 2>nul
echo.
echo ============================================
echo  [成功] ビルドと公開が完了しました。（v%VER%）
echo  ほかの PC は、統合ネームラベルを開くと「新しい版があります」と出ます。
echo ============================================
echo.
pause
exit /b 0

:nover
echo [注意] exe の版を読み取れなかったため、公開は行いませんでした。
goto :localok

:nogh
echo [注意] gh（GitHub CLI）が入っていないため、公開は行いませんでした。
echo   1. https://cli.github.com/ から GitHub CLI を入れてください。
echo   2. コマンドプロンプトで gh auth login を1回実行し、GitHub にログインしてください。
echo   そのあと もう一度 更新.bat を実行すると、公開まで進みます。
goto :localok

:noauth
echo [注意] gh が GitHub にログインしていないため、公開は行いませんでした。
echo   コマンドプロンプトで gh auth login を1回実行し、GitHub にログインしてください。
echo   そのあと もう一度 更新.bat を実行すると、公開まで進みます。
goto :localok

:pubfail
echo [注意] GitHub リリースの公開に失敗しました。このPCのビルドは完了しています。
echo   上のメッセージを確認し、gh auth status でログイン状態を確かめてください。
goto :localok

:localok
echo.
echo ============================================
echo  [成功] このPCでのビルドは完了しました。（公開はしていません）
echo  出力先: "%EXE%"
echo ============================================
echo.
pause
exit /b 0

:fail
echo.
echo ============================================
echo  [失敗] 更新できませんでした。上のメッセージを確認してください。
echo  Visual Studio Installer で「.NET デスクトップ開発」ワークロード
echo  （.NET Framework 4.8 開発ツールを含む）が入っているか確認してください。
echo ============================================
echo.
pause
exit /b 1

:failplain
echo.
echo ============================================
echo  [失敗] 更新を中止しました。上のメッセージを確認してください。
echo ============================================
echo.
pause
exit /b 1
