[CmdletBinding()]
param(
    [Parameter(Position = 0)]
    [ValidateSet('Setup', 'Start', 'Stop', 'Status', 'Connect', 'Sql', 'VerifyBackup')]
    [string] $Action = 'Status',
    [ValidateSet('Dev', 'Test', 'Migration')]
    [string] $Database = 'Dev',
    [string] $File,
    [string] $Query,
    [string] $Archive
)

# Windows 사용자 한 명의 개발용 클러스터다. 서비스 등록, 전역 경로 변경, 기존 DB 초기화는 하지 않는다.
$ErrorActionPreference = 'Stop'
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
if ([Security.Principal.WindowsPrincipal]::new($identity).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw '관리자 권한이 없는 PowerShell에서 실행하세요.'
}
$homeDir = [Environment]::GetFolderPath('LocalApplicationData')
$appDir = Join-Path $homeDir 'BattlePuzzleGame'
$root = Join-Path $appDir 'Postgres'
$bin = Join-Path $root 'pgsql\bin'
$data = Join-Path $root 'data'
$marker = Join-Path $root 'battle-puzzle.port'
$db = 'puzzle_' + $Database.ToLowerInvariant()
$passfile = Join-Path $root "$db.pgpass"
$owner = 'cluster_owner'
$restoreRule = 'host puzzle_test_restore puzzle_test 127.0.0.1/32 scram-sha-256'
$url = 'https://get.enterprisedb.com/postgresql/postgresql-17.12-4-windows-x64-binaries.zip'
$sha256 = 'a8cc32b7b87f849fe02f53a07a08f5f3fea1941bd607d347f1454e0502806a08'
$OutputEncoding = [Text.UTF8Encoding]::new($false)

function Assert-PuzzleDirectory([string] $Path) {
    if (Test-Path -LiteralPath $Path) {
        $item = Get-Item -LiteralPath $Path -Force
        if (!$item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "예상하지 않은 경로입니다. $Path"
        }
    }
}

function New-PuzzlePassword {
    $bytes = [byte[]]::new(32)
    $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
    return [Convert]::ToBase64String($bytes)
}

function Test-PuzzleRunning {
    $pidPath = Join-Path $data 'postmaster.pid'
    if (!(Test-Path -LiteralPath $pidPath)) { return $false }
    $lines = Get-Content -LiteralPath $pidPath -TotalCount 8
    $process = Get-Process -Id ([int]$lines[0]) -ErrorAction SilentlyContinue
    if (!$process) { return $false }
    if ($lines[1].Replace('/', '\') -ne $data -or [int]$lines[3] -ne $port -or
        $lines[5] -ne '127.0.0.1' -or $process.Path -ne (Join-Path $bin 'postgres.exe')) {
        throw '실행 중인 프로세스와 로컬 게임 DB 설정이 달라 작업을 중단합니다.'
    }
    return $true
}

function Start-PuzzleDatabase {
    if (!(Test-PuzzleRunning)) {
        & "$bin\pg_ctl.exe" -D $data -l "$root\postgres.log" -w start
        if ($LASTEXITCODE -ne 0 -or !(Test-PuzzleRunning)) {
            throw "시작 실패. 포트 $port 점유 여부와 $root\postgres.log 파일을 확인하세요."
        }
    }
}

function Invoke-PuzzleSql([string] $Role, [string] $DbName, [string] $Sql, [string] $Source) {
    $env:PGPASSFILE = Join-Path $root "$Role.pgpass"
    $options = @('-X', '-w', '-h', '127.0.0.1', '-p', $port, '-U', $Role, '-d', $DbName, '-v', 'ON_ERROR_STOP=1')
    if ($Source) {
        & "$bin\psql.exe" @options -f $Source
    } elseif ($Role -eq $owner) {
        # 역할 암호를 프로세스 인자와 오류 출력에 남기지 않는다.
        $Sql | & "$bin\psql.exe" @options -q 2>$null
    } else {
        $Sql | & "$bin\psql.exe" @options
    }
    if ($LASTEXITCODE -ne 0) { throw "SQL 실행 실패 ($DbName)" }
}

function Install-PuzzleDatabase {
    $zip = $Archive
    if (!$zip) {
        $zip = Join-Path $root 'postgresql.zip'
        & curl.exe --fail --show-error --silent --location --proto '=https' --max-time 600 --output $zip $url
        if ($LASTEXITCODE -ne 0) { throw 'EDB 다운로드 실패' }
    }
    if ((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -ne $sha256) {
        throw 'EDB가 공개한 SHA-256과 일치하지 않습니다.'
    }
    & tar.exe -xf $zip -C $root 'pgsql/bin' 'pgsql/lib' 'pgsql/share'
    if ($LASTEXITCODE -ne 0) { throw '압축 해제 실패' }
    if (!$Archive) { Remove-Item -LiteralPath $zip }

    $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
    $listener.Start()
    try { $script:port = $listener.LocalEndpoint.Port } finally { $listener.Stop() }
    $password = New-PuzzlePassword
    $pwFile = Join-Path $root 'init.key'
    [IO.File]::WriteAllText($pwFile, $password, [Text.Encoding]::ASCII)
    try {
        & "$bin\initdb.exe" -D $data -U $owner "--pwfile=$pwFile" --auth=scram-sha-256 --encoding=UTF8 --locale=C --no-instructions
        if ($LASTEXITCODE -ne 0) { throw '개발 클러스터 초기화 실패' }
    } finally {
        Remove-Item -LiteralPath $pwFile
    }
    $roles = @('puzzle_dev', 'puzzle_test', 'puzzle_migration')
    $access = @("host postgres $owner 127.0.0.1/32 scram-sha-256", $restoreRule)
    foreach ($role in $roles) { $access += "host $role $role 127.0.0.1/32 scram-sha-256" }
    Set-Content -LiteralPath "$data\pg_hba.conf" -Encoding Ascii -Value $access
    Add-Content -LiteralPath "$data\postgresql.conf" -Encoding Ascii -Value @(
        "listen_addresses = '127.0.0.1'", "port = $port", "password_encryption = 'scram-sha-256'",
        "log_statement = 'none'", "log_min_error_statement = 'panic'", "log_parameter_max_length_on_error = 0"
    )
    Set-Content -LiteralPath "$root\$owner.pgpass" -Encoding Ascii -Value "127.0.0.1:${port}:postgres:${owner}:$password"
    Start-PuzzleDatabase
    foreach ($role in $roles) {
        $password = New-PuzzlePassword
        Set-Content -LiteralPath "$root\$role.pgpass" -Encoding Ascii -Value "127.0.0.1:${port}:${role}:${role}:$password"
        Invoke-PuzzleSql $owner 'postgres' @"
CREATE ROLE $role LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION PASSWORD '$password';
CREATE DATABASE $role OWNER $role;
REVOKE ALL ON DATABASE $role FROM PUBLIC;
"@
        Invoke-PuzzleSql $role $role 'SELECT current_database(), current_user;'
    }
    Set-Content -LiteralPath $marker -Encoding Ascii -Value $port
}

# 검증 전용 DB의 게임 테이블만 비교한다. 원문과 인증 정보는 psql 결과에 포함하지 않는다.
function Get-PuzzleTableSummary([string] $DbName) {
    $sql = @'
SELECT format(
    $check$ SELECT %L, count(*), encode(sha256(convert_to(
        coalesce(string_agg(row_hash, '' ORDER BY row_hash), ''), 'UTF8')), 'hex')
        FROM (SELECT encode(sha256(convert_to(to_jsonb(t)::text, 'UTF8')), 'hex') AS row_hash
              FROM puzzle_game.%I AS t) AS rows $check$, tablename, tablename)
FROM pg_tables WHERE schemaname = 'puzzle_game' ORDER BY tablename
\gexec
SELECT 'account_versions', last_value, is_called FROM puzzle_game.account_versions;
SELECT 'admin_audit_id_seq', last_value, is_called FROM puzzle_game.admin_audit_id_seq;
'@
    $summary = $sql | & "$bin\psql.exe" -X -w -h 127.0.0.1 -p $port -U puzzle_test -d $DbName -qAt -v ON_ERROR_STOP=1
    if ($LASTEXITCODE -ne 0 -or !$summary) { throw "게임 테이블 비교 실패 ($DbName)" }
    foreach ($table in 'accounts', 'admin_audit', 'history', 'progress', 'receipts') {
        if (!($summary -match "^$table\|")) { throw "게임 테이블 누락 ($DbName, $table)" }
    }
    return $summary
}

function Test-PuzzleBackup {
    if ($Database -ne 'Test') { throw 'VerifyBackup에는 -Database Test를 지정하세요.' }
    Start-PuzzleDatabase
    $id = [Guid]::NewGuid().ToString('N')
    $dump = Join-Path $root "$id.dump"
    $restorePass = Join-Path $root "$id.pgpass"
    $created = $false
    try {
        $env:PGPASSFILE = $passfile
        $source = @(Get-PuzzleTableSummary 'puzzle_test')
        & "$bin\pg_dump.exe" -h 127.0.0.1 -p $port -U puzzle_test -w -d puzzle_test -Fc -f $dump
        if ($LASTEXITCODE -ne 0) { throw 'puzzle_test 백업 실패' }

        # 같은 이름의 기존 DB가 있으면 CREATE 단계에서 중단한다. 이번 호출이 만든 경우에만 정리한다.
        Invoke-PuzzleSql $owner 'postgres' 'CREATE DATABASE puzzle_test_restore TEMPLATE template0 OWNER puzzle_test;'
        $created = $true
        $record = (Get-Content -LiteralPath $passfile -Raw).Replace(':puzzle_test:puzzle_test:', ':puzzle_test_restore:puzzle_test:')
        [IO.File]::WriteAllText($restorePass, $record, [Text.Encoding]::ASCII)
        $env:PGPASSFILE = $restorePass
        & "$bin\pg_restore.exe" -h 127.0.0.1 -p $port -U puzzle_test -w -d puzzle_test_restore --single-transaction --no-owner $dump
        if ($LASTEXITCODE -ne 0) { throw '검증용 임시 DB 복원 실패' }
        $restored = @(Get-PuzzleTableSummary 'puzzle_test_restore')
        if (Compare-Object $source $restored -CaseSensitive) { throw '원본과 복원본의 테이블 내용이 다릅니다.' }
        foreach ($entry in $source) {
            $parts = $entry.Split('|')
            if ($parts[0] -in 'account_versions', 'admin_audit_id_seq') {
                Write-Output "OK  puzzle_game.$($parts[0])  sequence"
            } else {
                Write-Output "OK  puzzle_game.$($parts[0])  $($parts[1]) rows"
            }
        }
    } finally {
        try {
            if ($created) { Invoke-PuzzleSql $owner 'postgres' 'DROP DATABASE puzzle_test_restore;' }
        } finally {
            foreach ($path in $dump, $restorePass) {
                if (Test-Path -LiteralPath $path -PathType Leaf) { Remove-Item -LiteralPath $path }
            }
        }
    }
}

Assert-PuzzleDirectory $appDir
Assert-PuzzleDirectory $root
$install = $Action -eq 'Setup' -and !(Test-Path -LiteralPath $root)
if ($install) {
    New-Item -Path $root -ItemType Directory | Out-Null
    $acl = Get-Acl -LiteralPath $root
    $acl.SetAccessRuleProtection($true, $false)
    $acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new(
        $identity.User, 'FullControl', 'ContainerInherit, ObjectInherit', 'None', 'Allow'))
    Set-Acl -LiteralPath $root -AclObject $acl
} elseif (!(Test-Path -LiteralPath $marker -PathType Leaf)) {
    if (Test-Path -LiteralPath $root) { throw "기존 폴더를 덮어쓰지 않습니다. 설치 상태를 확인하세요. $root" }
    throw '먼저 LocalPostgres.ps1 Setup을 실행하세요.'
} else {
    Assert-PuzzleDirectory $data
    Assert-PuzzleDirectory (Join-Path $root 'pgsql')
    Assert-PuzzleDirectory $bin
    $port = [int](Get-Content -LiteralPath $marker -Raw)
    if ($port -lt 1024 -or $port -gt 65535) { throw '등록된 포트를 확인하세요.' }
}

# 외부 PostgreSQL 환경변수가 이 도구의 접속 대상이나 인증 방식을 바꾸지 않게 격리한다.
$previous = @{}
try {
    foreach ($key in 'PGHOSTADDR','PGSERVICE','PGSERVICEFILE','PGPASSFILE','PGPASSWORD','PGOPTIONS','PGSSLMODE','PGCLIENTENCODING') {
        $previous[$key] = [Environment]::GetEnvironmentVariable($key)
        [Environment]::SetEnvironmentVariable($key, $null)
    }
    $env:PGCLIENTENCODING = 'UTF8'
    if ($install) { Install-PuzzleDatabase }
    switch ($Action) {
        'Stop' {
            if (Test-PuzzleRunning) {
                & "$bin\pg_ctl.exe" -D $data -m fast -w stop
                if ($LASTEXITCODE -ne 0) { throw '로컬 DB 중지 실패' }
            }
        }
        'Setup' { Start-PuzzleDatabase }
        'Start' { Start-PuzzleDatabase }
        'VerifyBackup' { Test-PuzzleBackup; return }
        'Connect' {
            Start-PuzzleDatabase
            $env:ProgressStore = 'Postgres'
            $env:ConnectionStrings__Progress = "Host=127.0.0.1;Port=$port;Database=$db;Username=$db;Passfile=`"$passfile`";SSL Mode=Disable;Timeout=5"
        }
        'Sql' {
            if ([bool]$File -eq [bool]$Query) { throw '-File 또는 -Query 중 하나를 지정하세요.' }
            Start-PuzzleDatabase
            Invoke-PuzzleSql $db $db $Query $File
            return
        }
    }
    $state = if (Test-PuzzleRunning) { 'running' } else { 'stopped' }
    Write-Host "PostgreSQL 17.12  127.0.0.1:$port  $state  $db"
} finally {
    foreach ($key in $previous.Keys) { [Environment]::SetEnvironmentVariable($key, $previous[$key]) }
}
