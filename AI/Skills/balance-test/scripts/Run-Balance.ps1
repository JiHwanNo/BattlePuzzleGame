#Requires -Version 7.0
[CmdletBinding()]
param(
    [ValidatePattern('^[a-z]+(-[a-z0-9]+)?$')]
    [string]$Case = 'all',
    [string]$Cases = (Join-Path $PSScriptRoot '../references/CASES.md'),
    [switch]$Full,
    [string]$Baseline
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$skill = Get-Item -LiteralPath (Join-Path $PSScriptRoot '..')
if ($skill.LinkType -in 'Junction','SymbolicLink') { $skill = $skill.ResolveLinkTarget($true) }
$root = (Resolve-Path -LiteralPath (Join-Path $skill.FullName '../../..')).Path
$casesPath = (Resolve-Path -LiteralPath $Cases).Path
if ($Baseline) {
    if (!$Full) { throw '-Baseline은 -Full과 함께 사용하세요.' }
    $baselinePath = (Resolve-Path -LiteralPath $Baseline).Path
} else {
    $baselinePath = Join-Path $root 'Client/docs/LOBBY-TEST.md'
}

Push-Location -LiteralPath $root
try {
    $project = 'Client/Tests/PuzzleCore'
    $dll = "$project/bin/Release/net10.0/PuzzleCore.dll"
    dotnet build $project -c Release --nologo
    if ($LASTEXITCODE -ne 0) { throw '밸런스 검사 빌드 실패' }
    $run = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
    $directory = New-Item -ItemType Directory -Path 'build/balance' -Force
    $report = Join-Path $directory.FullName "$run-$Case.md"
    $rows = & dotnet $dll --balance-cases $casesPath $Case
    $code = $LASTEXITCODE
    if ($code -notin 0,2 -or !$rows) { throw "케이스 실행 실패 ($code)" }
    $rows | Set-Content -LiteralPath $report -Encoding utf8
    $rows | Write-Output
    $fingerprint = (Get-FileHash -LiteralPath $casesPath).Hash
    @("", ('실행 {0} · 선택 `{1}` · 조건표 SHA-256 `{2}`' -f $run, $Case, $fingerprint)) | Add-Content -LiteralPath $report
    Write-Output "보고서 $report"
    if ($Full) {
        foreach ($test in @('전투 회귀', '로비 기준 대조', '배치별 기준 대조')) {
            if ($test -eq '전투 회귀') {
                $log = & dotnet $dll 2>&1
            } elseif ($test -eq '로비 기준 대조') {
                $log = & dotnet $dll --balance-review $baselinePath 2>&1
            } else {
                $log = & dotnet $dll --balance-cases $baselinePath route 2>&1
            }
            $status = $LASTEXITCODE
            @("", "## $test (종료 코드 $status)", "", '```text') + $log + '```' | Add-Content -LiteralPath $report
            $log | Write-Output
            if ($test -ne '전투 회귀' -and $status -eq 2) {
                if ($code -eq 0) { $code = 2 }
            } elseif ($status -ne 0) {
                $code = 1
            }
        }
    }
    exit $code
} finally {
    Pop-Location
}
