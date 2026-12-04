# Пуска нова версия: build → Setup.exe → GitHub Release.
# Инсталираните копия я свалят и се обновяват сами.
#
#   .\release.ps1 1.0.0 "Какво е ново"
#   .\release.ps1 1.0.1 "Fix ..." -NoGit     # само билд + инсталатор локално, без git/GitHub
#
param(
    [Parameter(Mandatory)][string]$Version,
    [string]$Notes = "",
    [switch]$NoGit
)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Версията трябва да е от вида 1.2.3" }

# 1) версия в проекта
$csprojPath = "src\PokerStreamSlots.csproj"
$csproj = Get-Content $csprojPath -Raw -Encoding utf8
$csproj = $csproj -replace '<Version>[^<]*</Version>', "<Version>$Version</Version>"
Set-Content $csprojPath $csproj -Encoding utf8 -NoNewline

# 2) build + installer
if (Test-Path dist) { Remove-Item dist -Recurse -Force }
dotnet publish src -c Release -o dist
if ($LASTEXITCODE) { throw "build failed" }
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" /Q "/DAppVer=$Version" installer\setup.iss
if ($LASTEXITCODE) { throw "installer failed" }
Write-Host "Инсталатор: release\PokerStreamSlotsSetup.exe" -ForegroundColor Cyan
if ($NoGit) { return }

# 3) git + GitHub release
# git пише предупреждения (напр. LF/CRLF) в stderr — в PowerShell 5.1 това иначе се брои за грешка.
$ErrorActionPreference = 'Continue'
git add -A 2>$null
$msg = ("v$Version $Notes").Trim()
git commit -q -m $msg
if ($LASTEXITCODE) { throw "git commit failed" }
git tag "v$Version"
git push -q origin HEAD --tags 2>&1 | Out-Host
if ($LASTEXITCODE) { throw "git push failed" }
gh release create "v$Version" release\PokerStreamSlotsSetup.exe --title "v$Version" --notes ($(if ($Notes) { $Notes } else { "v$Version" }))
if ($LASTEXITCODE) { throw "gh release failed" }

Write-Host "`nГотово: v$Version е публикувана. Инсталираните копия ще се обновят при следващото пускане." -ForegroundColor Green
