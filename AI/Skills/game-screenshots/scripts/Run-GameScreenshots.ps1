[CmdletBinding()]
param(
    [string]$Source,
    [string]$Destination,
    [string]$Editor
)

$ErrorActionPreference = 'Stop'
$stamp = Get-Date -Format 'yyyy-MM-dd HHmmss-fff'
if (!$Destination) {
    $desktop = [Environment]::GetFolderPath([Environment+SpecialFolder]::DesktopDirectory)
    if (!$desktop) { throw 'Windows 바탕화면 경로를 찾을 수 없습니다.' }
    $Destination = Join-Path $desktop "게임 스크린샷/$stamp"
}
if (Test-Path -LiteralPath $Destination) { throw "이미 존재하는 폴더입니다. $Destination" }

if (!(Test-Path -LiteralPath 'Client/ProjectSettings/ProjectVersion.txt')) {
    throw 'BattlePuzzleGame 저장소 루트에서 실행하세요.'
}
$previousPath = $env:PYTHONPATH
try {
    if (Test-Path -LiteralPath 'build/ui-skill-check/PIL') {
        $env:PYTHONPATH = (Resolve-Path 'build/ui-skill-check').Path
    }
    py -3 -B -c "from PIL import Image, ImageDraw, ImageFilter, ImageFont, ImageStat"
    if ($LASTEXITCODE -ne 0) { throw '먼저 py -3 -m pip install --target build/ui-skill-check Pillow 를 실행하세요.' }
    if (!$Source) {
        $Source = "build/UI-$stamp"
        $options = @()
        if ($Editor) { $options = @('--editor', $Editor) }
        py -3 -B "$PSScriptRoot/capture.py" $Source @options
        if ($LASTEXITCODE -ne 0) { throw "촬영 중단. 로그 위치 $Source" }
    }
    py -3 -B "$PSScriptRoot/gallery.py" $Source $Destination
    if ($LASTEXITCODE -ne 0) { throw "갤러리 검사 실패. 원본 위치 $Source" }
} finally {
    $env:PYTHONPATH = $previousPath
}
Get-Item -LiteralPath (Join-Path $Destination '00 전체 보기.html'), (Join-Path $Destination '01 주요 화면.png') |
    Select-Object -ExpandProperty FullName
