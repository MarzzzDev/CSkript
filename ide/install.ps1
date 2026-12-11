$ErrorActionPreference = "Continue"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path

Write-Host ""
Write-Host "=== CSkript IDE Support Installer ===" -ForegroundColor Cyan

# 1. Visual Studio Code
$codeCmd = Get-Command code -ErrorAction SilentlyContinue
if ($codeCmd) {
    $vsix = Join-Path $root "cskript-vscode.vsix"
    Write-Host "[VS Code] Installing cskript-vscode.vsix..." -ForegroundColor Green
    & $codeCmd.Source --install-extension $vsix --force | Out-Host
} else {
    Write-Host "[VS Code] 'code' CLI not found (install manually via Extensions -> ... -> Install from VSIX -> cskript-vscode.vsix)" -ForegroundColor Yellow
}

# 2. Visual Studio (2019/2022/2026) TextMate Extension
$vsTarget = Join-Path $env:USERPROFILE ".vs\Extensions\cskript"
New-Item -ItemType Directory -Path $vsTarget -Force | Out-Null
Copy-Item -Path (Join-Path $root "visualstudio\cskript\*") -Destination $vsTarget -Recurse -Force
Write-Host "[Visual Studio] Installed TextMate grammar to $vsTarget" -ForegroundColor Green

# 3. IntelliJ IDEA / Rider / JetBrains IDEs
$jbBundleDest = Join-Path $env:USERPROFILE ".cskript-textmate"
New-Item -ItemType Directory -Path $jbBundleDest -Force | Out-Null
Copy-Item -Path (Join-Path $root "jetbrains\cskript-textmate\*") -Destination $jbBundleDest -Recurse -Force

$jbRoot = Join-Path $env:APPDATA "JetBrains"
$jbDirs = @()
if (Test-Path $jbRoot) {
    $jbDirs = Get-ChildItem $jbRoot -Directory -ErrorAction SilentlyContinue
}
if ($jbDirs.Count -gt 0) {
    foreach ($d in $jbDirs) {
        $tplDir = Join-Path $d.FullName "templates"
        New-Item -ItemType Directory -Path $tplDir -Force | Out-Null
        Copy-Item (Join-Path $root "jetbrains\CSkript.xml") (Join-Path $tplDir "CSkript.xml") -Force
        Write-Host "[JetBrains] Installed Live Templates to $($d.Name)" -ForegroundColor Green
    }
} else {
    Write-Host "[JetBrains] No JetBrains config folder found yet (copied TextMate bundle to $jbBundleDest)" -ForegroundColor Yellow
}

Write-Host ""
Write-Host "Done! Restart your IDE to activate CSkript highlighting & autocomplete." -ForegroundColor Cyan
Write-Host "For IntelliJ/Rider highlighting: Settings -> Editor -> TextMate Bundles -> '+' -> select $jbBundleDest" -ForegroundColor Gray
Write-Host ""
