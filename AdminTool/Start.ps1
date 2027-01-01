[CmdletBinding()]
param(
    [ValidateSet('Start','CopyKey','Build','Open','StopPreview')]
    [string] $Action = 'Start',
    [string] $GoogleJson,
    [switch] $SkipBuild
)

# 개발 PC의 PostgreSQL 전용이다. 게임과 관리자 화면은 같은 프로세스에서 서로 다른 포트를 사용한다.
$ErrorActionPreference = 'Stop'
$server = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\Server'))
$private = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'BattlePuzzleGame\Postgres'
$keyPath = Join-Path $private 'admin.dpapi'
$googlePath = Join-Path $private 'google-path.txt'
$app = Join-Path $private 'admin-app'
if ($Action -eq 'Open') { $app = Join-Path $private 'admin-preview' }
$dll = Join-Path $app 'PuzzleGame.Server.dll'

function Get-PuzzleLocalAdminKey {
    if (!(Test-Path -LiteralPath $keyPath -PathType Leaf)) {
        if ($Action -eq 'CopyKey') { throw '먼저 AdminTool\Start.ps1을 실행하세요.' }
        $random = [Security.Cryptography.RandomNumberGenerator]::Create()
        try {
            $bytes = New-Object byte[] 32
            $random.GetBytes($bytes)
            $key = [BitConverter]::ToString($bytes).Replace('-', '')
            $secure = ConvertTo-SecureString $key -AsPlainText -Force
            $encoded = ConvertFrom-SecureString $secure
            $file = [IO.File]::Open($keyPath, 'CreateNew', 'Write')
            try {
                $payload = [Text.Encoding]::UTF8.GetBytes($encoded)
                $file.Write($payload, 0, $payload.Length)
            } finally { $file.Dispose() }
        } finally { $random.Dispose() }
    }
    $secret = ConvertTo-SecureString ([IO.File]::ReadAllText($keyPath))
    return [System.Net.NetworkCredential]::new('', $secret).Password
}

function Invoke-PuzzlePreviewCommand([int] $TimeoutMs) {
    $pipe = [IO.Pipes.NamedPipeClientStream]::new('.', 'BattlePuzzle.Admin.7781',
        [IO.Pipes.PipeDirection]::InOut, [IO.Pipes.PipeOptions]::Asynchronous,
        [Security.Principal.TokenImpersonationLevel]::Identification)
    try {
        try { $pipe.Connect($TimeoutMs) } catch [TimeoutException] { return $false }
        if ($Action -eq 'StopPreview') {
            $pipe.WriteByte(0)
            Write-Host '조회 전용 서버에 종료를 요청했습니다.'
            return $true
        }
        $pipe.WriteByte(1)
        $buffer = New-Object byte[] 32
        $received = 0
        while ($received -lt $buffer.Length) {
            $read = $pipe.ReadAsync($buffer, $received, $buffer.Length - $received)
            if (!$read.Wait(5000) -or $read.Result -eq 0) { throw '접속 코드를 받을 수 없습니다.' }
            $received += $read.Result
        }
        $code = [BitConverter]::ToString($buffer).Replace('-', '')
        Start-Process -FilePath "http://127.0.0.1:7781/#launch=$code"
        Write-Host '조회 전용 어드민을 열었습니다. 종료 명령은 .\admin.cmd stop 입니다.'
        return $true
    } finally { $pipe.Dispose() }
}

if ($Action -in @('Open','StopPreview')) {
    if (Invoke-PuzzlePreviewCommand 400) { return }
    if ($Action -eq 'StopPreview') { Write-Host '실행 중인 조회 전용 서버가 없습니다.'; return }
}
if ($Action -eq 'CopyKey') {
    Set-Clipboard -Value (Get-PuzzleLocalAdminKey)
    Write-Host '관리자 키를 복사했습니다. http://127.0.0.1:7780/ 에 붙여넣은 후 클립보드를 비우세요.'
    return
}

if (!(Test-Path -LiteralPath (Join-Path $private 'battle-puzzle.port') -PathType Leaf)) {
    throw 'Server/LOCAL-DB.md에서 개발 DB 설치와 초기 스키마 적용을 먼저 확인하세요.'
}
if (!$SkipBuild -or $Action -eq 'Build') {
    & dotnet build (Join-Path $server 'PuzzleGame.Server.csproj') --configuration Release --output $app --nologo
    if ($LASTEXITCODE -ne 0) { throw '관리 서버 빌드 실패. 실행 중인 이전 버전이 있다면 먼저 종료하세요.' }
}
if ($Action -eq 'Build') { return }
$previous = @{}
$variables = @('ProgressStore','ConnectionStrings__Progress','EnableLocalAccount','EnableDevUid',
    'ReplayS3__Bucket','ReplayS3__UsbMode','Admin__Port','Admin__Key','Admin__Actor','Admin__Environment',
    'Auth__Google__ClientId','Auth__Google__ClientSecret','Auth__Google__RedirectUri')
foreach ($name in $variables) { $previous[$name] = [Environment]::GetEnvironmentVariable($name) }
if ($GoogleJson) { $GoogleJson = (Get-Item -LiteralPath $GoogleJson).FullName }
Push-Location -LiteralPath $server
try {
    & (Join-Path $server 'Tools\LocalPostgres.ps1') Connect -Database Dev
    $env:EnableLocalAccount = 'true'
    $env:EnableDevUid = 'true'
    $env:ReplayS3__Bucket = ''
    $env:ReplayS3__UsbMode = ''
    $env:Admin__Port = '7780'
    $env:Admin__Actor = [Environment]::UserName
    $env:Admin__Environment = 'Local · puzzle_dev'
    if ($Action -eq 'Open') {
        $env:Admin__Key = $null
        $env:Admin__Port = '7781'
        $env:Admin__Environment = '조회 전용 · puzzle_dev'
        $env:ConnectionStrings__Progress += ';Options=-c default_transaction_read_only=on'
        $process = Start-Process -FilePath 'dotnet' -ArgumentList @(('"' + $dll + '"'),'--admin-preview') `
            -WorkingDirectory $server -WindowStyle Hidden -PassThru
        if (!(Invoke-PuzzlePreviewCommand 15000)) {
            throw "조회 전용 서버를 시작하지 못했습니다. 7781 포트와 로컬 DB를 확인하세요. PID $($process.Id)"
        }
        return
    }
    $env:Admin__Key = Get-PuzzleLocalAdminKey
    $savePath = [bool]$GoogleJson
    if (!$GoogleJson -and (Test-Path -LiteralPath $googlePath)) {
        $GoogleJson = [IO.File]::ReadAllText($googlePath)
    }
    if ($GoogleJson) {
        $uri = 'http://localhost:7777/auth/callback/google'
        try {
            $path = (Get-Item -LiteralPath $GoogleJson).FullName
            $web = ([IO.File]::ReadAllText($path) | ConvertFrom-Json).web
            if (!$web.client_id -or !$web.client_secret -or $web.redirect_uris -cnotcontains $uri) { throw 'invalid' }
        } catch { throw 'Google 웹 클라이언트 JSON 경로와 승인된 리디렉션 URI를 확인하세요.' }
        $env:Auth__Google__ClientId = $web.client_id
        $env:Auth__Google__ClientSecret = $web.client_secret
        $env:Auth__Google__RedirectUri = $uri
        if ($savePath) { [IO.File]::WriteAllText($googlePath, $path) }
    }
    Write-Host '게임 http://localhost:7777/  관리자 http://127.0.0.1:7780/'
    & dotnet $dll --LocalPort 7777 --contentRoot $server --ProgressStore Postgres `
        --ConnectionStrings:Progress $env:ConnectionStrings__Progress
    if ($LASTEXITCODE -ne 0) { throw '서버 시작 또는 실행 실패' }
} finally {
    Pop-Location
    foreach ($name in $variables) { [Environment]::SetEnvironmentVariable($name, $previous[$name]) }
}
