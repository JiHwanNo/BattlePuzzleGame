#Requires -Version 7.0
param([Parameter(Mandatory)][string]$Dll)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$folder = New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) "balance-$([guid]::NewGuid())")
$first = Join-Path $folder.FullName '기본 표.md'
$second = Join-Path $folder.FullName '추가 표.md'
$template = @'
<!-- balance-cases -->
| ID | 단계 | 시드 | 표본 | 퍼즐 | 추가 골드 | 배치 | 추가 카드 | 기준 성공 | 확인할 점 |
|---|---:|---:|---:|---:|---:|---|---|---:|---|
| demo-stage | 2..4 | 1 | 1 | 0 | 0 | best | draw | - | 범위 선택 |
<!-- /balance-cases -->
'@
$checks = 0

function Assert-BalanceRun([string[]]$Arguments, [int]$Code, [string]$Pattern) {
    $log = & dotnet $Dll @Arguments 2>&1
    $status = $LASTEXITCODE
    if ($status -ne $Code -or ($log -join "`n") -notmatch $Pattern) {
        throw "조건표 검사 실패 $Arguments (기대 $Code $Pattern, 실제 $status) $log"
    }
    $script:checks++
}

try {
    $template | Set-Content -LiteralPath $first
    $single = $template.Replace('demo-stage','other-one').Replace('2..4','2')
    $single | Set-Content -LiteralPath $second
    Assert-BalanceRun @('--balance-cases',$folder.FullName,'demo,demo-stage-s3,other-one') 0 '실행 4건'
    Assert-BalanceRun @('--balance-cases',$first,'demo-stage-s3') 0 '실행 1건'
    Assert-BalanceRun @('--balance-cases',$first,'demo,typo') 1 'typo'
    Assert-BalanceRun @('--balance-routes',$first) 2 'route-20x3'
    $template | Set-Content -LiteralPath $second
    Assert-BalanceRun @('--balance-cases',$folder.FullName) 1 'ID 중복'
    $template.Replace('2..4','4..2') | Set-Content -LiteralPath $second
    Assert-BalanceRun @('--balance-cases',$second) 1 '4행'
    $template.Replace('draw | -','draw | 1') | Set-Content -LiteralPath $second
    Assert-BalanceRun @('--balance-cases',$second) 1 '단계 범위'
    $single.Replace('draw','InvalidCardId') | Set-Content -LiteralPath $second
    Assert-BalanceRun @('--balance-cases',$second) 1 '등록되지 않은 카드'
    $single.Replace('draw',(('Rabbit,' * 1000) + 'TrapFire')) | Set-Content -LiteralPath $second
    Assert-BalanceRun @('--balance-cases',$second) 1 '뽑을 수 있습니다'
    # 보유 기준을 의도적으로 0으로 두어 성공 수 외의 차이도 감지하는지 확인한다.
    $extended = $single.Replace('확인할 점 |','확인할 점 | 기준 보유 | 기준 돌파 | 기준 시간 초과 |')
    $extended = $extended -replace '(?m)^(\|---[^\r\n]+)', '$1---:|---:|---:|'
    $extended.Replace('draw | - | 범위 선택 |','draw | 1 | 범위 선택 | 0 | 0 | 0 |') | Set-Content -LiteralPath $second
    Assert-BalanceRun @('--balance-cases',$second) 2 '보유 0→'
    Write-Output "조건표 실행기 ${checks}건 검증 통과"
} finally {
    foreach ($file in @($first,$second)) {
        if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file }
    }
    Remove-Item -LiteralPath $folder.FullName
}
