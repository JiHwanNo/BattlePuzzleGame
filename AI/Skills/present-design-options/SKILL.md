---
name: present-design-options
description: 여러 이미지 시안을 만들거나 다시 보여 달라는 요청에서, 완성된 시안을 번호로 비교할 수 있게 보여 주고 Windows 탐색기로 시안 이미지가 든 폴더를 연다.
---

# 시안 보여주기

1. 이번 요청의 시안에 번호나 이름을 붙이고, 사용자가 볼 최종 이미지들을 같은 폴더에 모은다. 수정 시안은 이전 회차와 구분한다. 게임 화면에 적용해 비교하는 작업이면 그 폴더에 실제 크기의 화면 시안을 둔다.
2. 요청한 시안이 모두 생성되어 열리는지 확인한다. 비교 이미지가 있으면 그 이미지를, 없으면 첫 번째 시안을 화면에 띄운다. 이어서 **개별 시안 파일이 바로 보이는 폴더**를 Windows 탐색기로 한 번 연다. 이미 만든 시안을 다시 보여 달라고 하면 같은 결과를 사용한다.
3. 응답에 비교 이미지 또는 시안과 해당 폴더의 링크를 남긴다. 사용자가 적용할 시안을 고르는 작업이면 번호를 선택할 수 있게 한다.

PowerShell에서 `$previewImage`는 화면에 띄울 이미지의 경로, `$firstOption`은 첫 번째 개별 시안의 경로로 지정한다.

```powershell
$previewFolder = (Get-Item -LiteralPath $firstOption -ErrorAction Stop).DirectoryName
try {
    Invoke-Item -LiteralPath $previewImage -ErrorAction Stop
} finally {
    Invoke-Item -LiteralPath $previewFolder -ErrorAction Stop
}
```
