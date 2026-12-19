<#
.SYNOPSIS
  게임이 보낸 버그 리포트를 본다 / 상태를 바꾼다 (tools/stats-worker 의 /v1/bugs — 관리자 열쇠가 있어야 한다).

.EXAMPLE
  ./bugs.ps1                              # 새(new) 리포트 목록
  ./bugs.ps1 -Status all -Since 40        # 40 번 뒤의 모든 리포트
  ./bugs.ps1 -Id 42                       # 42 번 하나를 자세히(오류 기록 끝까지)
  ./bugs.ps1 -Id 42 -Save                 # 42 번에 붙어 온 세이브를 bug-42-<이름>.json 으로 꺼낸다(-Out 폴더, 기본 지금 폴더)
  ./bugs.ps1 -Id 42 -Shot                 # 42 번에 붙어 온 스크린샷을 bug-42.jpg 로 꺼낸다(받는 곳은 30일만 둔다)
  ./bugs.ps1 -Mark 42 -Status fixed -Note "v1.0.43 에서 고침"
  ./bugs.ps1 -Url http://127.0.0.1:8833 -KeyFile .\test-key.txt   # 로컬 wrangler dev 에 대고

  관리자 열쇠는 -KeyFile(기본 ~\.dueldx-bug-admin-key) 의 첫 줄 — worker 비밀 BUG_ADMIN_KEY 와 같은 값.
  받는 곳 주소는 -Url, 없으면 저장소 뿌리의 stats-url.txt.
#>
param(
  [int]$Mark = 0,
  [string]$Status = '',
  [string]$Note,
  [int]$Since = 0,
  [int]$Id = 0,
  [int]$Limit = 100,
  [string]$Url = '',
  [string]$KeyFile = (Join-Path $HOME '.dueldx-bug-admin-key'),
  [switch]$Json,
  [switch]$Save,
  [switch]$Shot,
  [string]$Out = '.'
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

if (-not (Test-Path $KeyFile)) { throw "관리자 열쇠 파일이 없습니다: $KeyFile (worker 비밀 BUG_ADMIN_KEY 와 같은 값을 한 줄로)" }
$key = (Get-Content -Raw $KeyFile).Trim()

if (-not $Url) {
  $urlFile = Join-Path $PSScriptRoot '..\..\stats-url.txt'
  $Url = Get-Content $urlFile | ForEach-Object { $_.Trim() } | Where-Object { $_ -and -not $_.StartsWith('#') } | Select-Object -First 1
  if (-not $Url) { throw "받는 곳 주소가 없습니다 — -Url 을 주거나 stats-url.txt 에 적으세요" }
}
$Url = $Url.TrimEnd('/')
$headers = @{ Authorization = "Bearer $key" }

function Call([string]$method, [string]$path, $body = $null) {
  $req = @{ Method = $method; Uri = "$Url$path"; Headers = $headers }
  if ($null -ne $body) {
    $req.Body = [System.Text.Encoding]::UTF8.GetBytes(($body | ConvertTo-Json -Compress))
    $req.ContentType = 'application/json; charset=utf-8'
  }
  Invoke-RestMethod @req
}

# ── 상태 바꾸기 ──────────────────────────────────────────────────────────────
if ($Mark -gt 0) {
  if (-not $Status) { throw "-Status 를 주세요 (new · seen · fixed · wontfix · dup …)" }
  $body = @{ status = $Status }
  if ($PSBoundParameters.ContainsKey('Note')) { $body.note = $Note }
  $r = Call 'POST' "/v1/bugs/$Mark/status" $body
  Write-Output "#$($r.id) → $($r.status)"
  return
}

# ── 목록 ───────────────────────────────────────────────────────────────────
if (-not $Status) { $Status = if ($Id -gt 0) { 'all' } else { 'new' } }
$from = if ($Id -gt 0) { $Id - 1 } else { $Since }
$take = if ($Id -gt 0) { 1 } else { $Limit }
$r = Call 'GET' ("/v1/bugs?since=$from&status=$([uri]::EscapeDataString($Status))&limit=$take")
$bugs = @($r.bugs)
if ($Id -gt 0) { $bugs = @($bugs | Where-Object { $_.id -eq $Id }) }

# ── 붙어 온 스크린샷 꺼내기 — 받는 곳 bug_shots 표(30일 뒤 지운다) ──────────────
if ($Shot) {
  if ($Id -le 0) { throw "-Shot 은 -Id 와 함께 주세요" }
  New-Item -ItemType Directory -Force $Out | Out-Null
  $path = Join-Path (Resolve-Path $Out) "bug-$Id.jpg"
  try { Invoke-WebRequest -Uri "$Url/v1/bugs/$Id/shot" -Headers $headers -OutFile $path }
  catch { Write-Output "#$Id 에는 스크린샷이 없습니다(안 보냈거나 30일이 지나 지웠다)"; return }
  Write-Output "스크린샷 → $path ($((Get-Item $path).Length) 바이트)"
  return
}

# ── 붙어 온 세이브 꺼내기 — 게임이 gzip 해 base64 로 context.save.gz 에 싣는다(duel-dx/System/BugReport.cs AttachSave) ──
if ($Save) {
  if ($Id -le 0) { throw "-Save 는 -Id 와 함께 주세요" }
  $s = $bugs[0].context.save
  if (-not $s) { Write-Output "#$Id 에는 세이브가 없습니다"; return }
  if (-not $s.gz) { Write-Output "#$Id 세이브 $($s.name) 는 실리지 않았습니다: $($s.skipped)"; return }
  $packed = [Convert]::FromBase64String($s.gz)
  $in = [System.IO.MemoryStream]::new($packed); $gz = [System.IO.Compression.GZipStream]::new($in, [System.IO.Compression.CompressionMode]::Decompress)
  $outStream = [System.IO.MemoryStream]::new(); $gz.CopyTo($outStream); $gz.Dispose()
  $path = Join-Path (Resolve-Path $Out) ("bug-$Id-" + $s.name)
  [System.IO.File]::WriteAllBytes($path, $outStream.ToArray())
  Write-Output "세이브 $($s.name)($($s.at), $($outStream.Length) 바이트) → $path"
  return
}

if ($Json) { $bugs | ConvertTo-Json -Depth 8; return }
if ($bugs.Count -eq 0) { Write-Output "($Status 리포트 없음)"; return }

foreach ($b in $bugs) {
  $c = $b.context
  $when = ([datetime]$b.created_at).ToLocalTime().ToString('yyyy-MM-dd HH:mm')
  Write-Output ("━━ #{0}  {1}  v{2}  [{3}]  설치 {4}" -f $b.id, $when, $b.version, $b.status, $b.install.Substring(0, 8))
  Write-Output ("   자리: {0} · 파트{1} · 난이도 {2}{3}" -f $c.where, $c.part, $c.difficulty, $(if ($c.battle) { " · Btl $($c.battle) $($c.battleTitle) 턴 $($c.turn)" } else { '' }))
  Write-Output ("   환경: {0} · {1} · {2} · {3}{4}{5}" -f $c.game, $c.os, $c.platform, $c.res, $(if ($c.fullscreen) { ' 전체화면' } else { '' }), $(if ($c.hiResUi) { ' 새UI' } else { '' }))
  if ($c.mods -and @($c.mods).Count) { Write-Output ("   모드: " + (@($c.mods) -join ', ')) }
  if ($c.loadError) { Write-Output ("   읽기 오류: " + $c.loadError) }
  if ($c.shot) { Write-Output ("   스크린샷: {0}KB — -Shot 으로 꺼낸다({1}일 뒤 지움)" -f [math]::Ceiling($c.shot.bytes / 1024), $c.shot.days) }
  if ($c.save) { Write-Output ("   세이브: {0} ({1}){2}" -f $c.save.name, $c.save.at, $(if ($c.save.gz) { ' — -Save 로 꺼낸다' } else { ' — 안 실림: ' + $c.save.skipped })) }
  if ($c.crashLog) {
    $lines = @($c.crashLog -split "`n")
    if ($Id -gt 0) { Write-Output "   오류 기록($($c.crashLogAt)):"; $lines | ForEach-Object { Write-Output "     $_" } }
    else { Write-Output ("   오류 기록({0}, {1}줄): {2}" -f $c.crashLogAt, $lines.Count, (($lines | Where-Object { $_.Trim() } | Select-Object -First 2) -join ' / ')) }
  }
  if ($b.note) { Write-Output ("   메모: " + $b.note) }
  Write-Output ""
  ($b.text -split "`n") | ForEach-Object { Write-Output "   $_" }
  Write-Output ""
}
