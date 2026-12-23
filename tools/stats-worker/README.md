# 전투 통계 받는 곳 (Cloudflare Worker + D1)

게임이 전투가 끝날 때 보내는 어빌리티 셈(인물마다 어느 어빌리티를 몇 번 썼고 피해를 얼마 넣었나)을 받아 D1 의 `skill_reports` 에 판 하나 한 줄(JSON)로 쌓는다.
보내는 쪽은 `duel-dx/System/BattleStats.cs`.

## 처음 한 번 올리기

```
cd tools/stats-worker
npx wrangler login
npx wrangler d1 create war-of-genesis-stats          # 찍히는 database_id 를 wrangler.toml 에 넣는다
npx wrangler d1 execute war-of-genesis-stats --remote --file=schema.sql
npx wrangler deploy                          # https://war-of-genesis-stats.<계정>.workers.dev 주소가 찍힌다
```

찍힌 주소를 저장소 뿌리의 `stats-url.txt` 에 한 줄로 적어야 게임이 보내기 시작한다(비어 있으면 안 보낸다).

## 보기

- 대시보드: `https://…workers.dev/dashboard` — 어빌리티 순위(파트1 · 파트2, 사용 · 피해 · 1회당 피해 · 처치로 줄 세우기) · 인물별. 모은 것 전체만 본다(기간 · 버전 거르기 없음). 지금은 누구나 볼 수 있다.
  이름 표(`src/names.js`)는 `python tools/stats-worker/make_names.py` 로 다시 뽑는다.

- 버그 리포트 탭은 용의기사2 리메이크의 리포트(`fd2-remake` D1, 바인딩 `FD2_DB`)도 같이 보여 주고 상태도 바꾼다. 「용의기사2」 탭은 그 리포트를 상태 · 버전 · 기기 · 화면 · 날짜별로 센 표와 목록을 따로 보여 준다(`GET /v1/fd2/summary`, 관리자 키). 받는 곳은 그대로 `fd2-remake/tools/bug-worker`.
- 집계: `https://…workers.dev/v1/top` — 어빌리티별 쓴 횟수 · 피해 · 처치 합계
- 마음대로 묻기:

```
npx wrangler d1 execute war-of-genesis-stats --remote --command "SELECT ability, SUM(uses) u, SUM(damage) d FROM skill_rows GROUP BY ability ORDER BY d DESC LIMIT 20"
```

판 요약(`battles` 표 — 전투 번호 · 승패 · 턴 · 시간 · 화면 설정 · 기기 · 켠 모드 …)은 2026-12-15 에 뺐다. 전송량과 D1 용량을 줄이려고, 잘 안 보던 것이라서다
(`migrations/0006_drop_battles.sql` 로 표도 지웠다). 그래서 승률 · 분기별 · 날짜별 · 모드 · 환경 탭이 없어졌다.
옛 판 게임은 그 칸들을 계속 실어 보내지만 worker 가 버리고 `skills` 만 넣는다.

## 적히는 것

`skill_reports`(판 하나에 한 줄: 판 번호(report, 무작위) + `skills` = 인물 × 어빌리티마다 `[인물, 어빌리티, work, 레벨, 사용, 명중, 피해, 처치, 회복]` 의 JSON 배열)만.
물을 때는 `skill_rows` 뷰가 예전 `skill_stats` 꼴(한 줄에 인물 × 어빌리티 하나)로 풀어 준다.
2026-12-17 전에는 `skill_stats` 에 인물 × 어빌리티마다 한 줄씩 넣었다 — 줄마다 판 번호를 되풀이해 D1 용량 대부분을 먹어서 묶었다(`migrations/0008_skill_reports.sql`).
이름 · 계정 · IP · 세이브 내용은 적지 않는다.

`play_days`(하루 한 줄: 한국 날짜 · 파트1 초 · 파트2 초 · 이용자 수) — 플레이 시간. 게임(`duel-dx/System/PlayClock.cs`)이 쌓아 둔 초를 전투 통계의 `play: { p1, p2, first }` 로 얹어 보내고,
받는 쪽은 그날 줄에 더하기만 한다(요청은 안 늘고 전투마다 한 줄 갱신). `first` 는 그 PC 가 그날 처음 보내는 것이라는 표시 — 설치 번호 없이 이용자 수를 센다. 오버뷰의 창세기전3 카드가 이것이다.
새로 올릴 때는 `migrations/0010_play_days.sql` 을 먼저 돌리고 배포한다.

## 버그 리포트

게임의 「버그 리포트」(파트2 타이틀 오른쪽 아래 · 파트1 타이틀 PART 2 위 · 시스템 메뉴)가 글 쓰는 창을 띄우고, 쓴 글을 여기로 보낸다
(`duel-dx/System/BugReport.cs`). 「익명 전투 통계 보내기」를 꺼 두어도 보낸다(사용자가 보내기를 눌렀으니). 못 보내면 `%APPDATA%\DuelDx\bug-queue` 에 두었다가 다음에 켤 때 다시 보낸다.

- `POST /v1/bug` — `{ v: 1, install, version, text, context }`. 글 8000자 · context 32KB · 몸 48KB 까지. 설치 하나가 한 시간에 10 건(모두 합쳐 300 건)을 넘으면 429. `{ ok, id }` 를 돌려준다.
- `GET /v1/bugs?since=<id>&status=new&limit=100` — 관리자만(`Authorization: Bearer <BUG_ADMIN_KEY>`, 아니면 401). `status=all` 이면 모두.
- `POST /v1/bugs/<id>/status` `{ status, note }` — 관리자만. status 는 소문자 낱말(new · seen · fixed · wontfix · dup …), note 는 2000자까지(안 주면 그대로).

`context` 에 게임이 붙이는 것: 판 번호 · OS · 기기 갈래 · 화면 크기 · 지금 자리(장면 꼬리표 「Btl 0045 · 턴 3」) · 전투 · 필드 · 챕터 · 난이도 · 켠 모드 ·
읽기 오류 · `%TEMP%\dueldx_crash.log` 의 끝(200줄 · 20KB). 경로의 사용자 폴더 · 사용자 이름은 `%USERPROFILE%` · `<user>` 로 바꿔 보낸다.

### 올리기(처음 한 번)

```
cd tools/stats-worker
npx wrangler d1 execute war-of-genesis-stats --remote --file=migrations/0002_bug_reports.sql   # bug_reports 표
npx wrangler secret put BUG_ADMIN_KEY                                                         # 관리자 열쇠(16자 넘게) — 물으면 붙여 넣는다
npx wrangler deploy
```

열쇠는 아무 긴 무작위 글이면 된다 — PowerShell: `-join ((48..57)+(97..122) | Get-Random -Count 40 | % {[char]$_})`.
같은 값을 `~\.dueldx-bug-admin-key` 에 한 줄로 적어 두면 `bugs.ps1` 이 읽는다.

### 보기 · 고치기 — `bugs.ps1`

```
./bugs.ps1                                        # 새(new) 리포트: 번호 · 때 · 판 · 자리 · 환경 · 모드 · 오류 기록 첫 줄 · 글
./bugs.ps1 -Id 42                                 # 하나를 자세히(오류 기록 전부)
./bugs.ps1 -Status all -Since 40                  # 40 번 뒤 모두   (-Json 이면 JSON 그대로)
./bugs.ps1 -Mark 42 -Status fixed -Note "v1.0.43 에서 고침"
```

로컬 시험: `npx wrangler d1 execute war-of-genesis-stats --local --file=schema.sql` 뒤
`npx wrangler dev --local --port 8833 --var BUG_ADMIN_KEY:<열쇠>`, 게임은 `DUELDX_STATS_URL=http://127.0.0.1:8833` 으로 그쪽에 보낸다
(화면 밖 시험은 `DUELDX_OFFSCREEN=1 DUELDX_BUGREPORT_TEXT=<글>` — 창 없이 켜자마자 그 글을 보낸다). `./bugs.ps1 -Url http://127.0.0.1:8833 -KeyFile <열쇠 파일>`.
