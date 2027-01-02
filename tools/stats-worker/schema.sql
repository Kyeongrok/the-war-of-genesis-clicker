-- 전투 통계 D1 표 — wrangler d1 execute war-of-genesis-stats --remote --file=schema.sql
-- 판 요약(battles 표)은 2026-12-15 에 뺐다(전송량 · 용량을 줄이려고, migrations/0006_drop_battles.sql). 게임은 어빌리티 셈만 보낸다.

-- 어빌리티 셈 — 판 하나에 한 줄(2026-12-17 부터, migrations/0008_skill_reports.sql). 그 전엔 skill_stats(인물 × 어빌리티마다 한 줄)였다.
-- skills = [[chr, ability, work, level, uses, hits, damage, kills, heal], …] — 인물(Chr 번호) · 어빌리티(일반 공격 0) · work 번호 · 레벨 · 사용 · 명중 · 피해 · 처치 · 회복.
CREATE TABLE IF NOT EXISTS skill_reports (
  report TEXT PRIMARY KEY,        -- 게임이 판마다 만든 번호(다시 보내도 한 번만 들어가게)
  skills TEXT NOT NULL
) WITHOUT ROWID;

-- 집계 · 마음대로 묻기용 — 예전 skill_stats 꼴(report, chr, ability, work, level, uses, hits, damage, kills, heal)로 풀어 보인다.
CREATE VIEW IF NOT EXISTS skill_rows AS
  SELECT r.report,
         j.value ->> 0 AS chr,  j.value ->> 1 AS ability, j.value ->> 2 AS work, j.value ->> 3 AS level,
         j.value ->> 4 AS uses, j.value ->> 5 AS hits,    j.value ->> 6 AS damage, j.value ->> 7 AS kills, j.value ->> 8 AS heal
  FROM skill_reports r, json_each(r.skills) j;

-- 집계 결과를 잠깐 들고 있는 표(src/index.js 의 cached) — 없으면 worker 가 처음 쓸 때 만든다.
CREATE TABLE IF NOT EXISTS cache (
  key  TEXT PRIMARY KEY,
  at   INTEGER NOT NULL,          -- 만든 때(ms)
  body TEXT NOT NULL              -- 집계 JSON
);

-- 버그 리포트(게임의 「버그 리포트」 창) — 이미 있는 DB 에는 migrations/0002_bug_reports.sql 을 돌린다.
CREATE TABLE IF NOT EXISTS bug_reports (
  id         INTEGER PRIMARY KEY AUTOINCREMENT,
  created_at TEXT NOT NULL,              -- 받은 때(ISO, UTC)
  version    TEXT NOT NULL,              -- 게임 판 번호
  install    TEXT NOT NULL,              -- 설치할 때 만든 무작위 번호(전투 통계와 같은 것)
  text       TEXT NOT NULL,              -- 사용자가 쓴 글(8000자까지)
  context    TEXT NOT NULL,              -- 게임이 붙인 것(JSON: 판 · OS · 화면 · 전투 · 난이도 · 모드 · 오류 기록 끝)
  status     TEXT NOT NULL DEFAULT 'new',-- new · seen · fixed · wontfix · dup …
  note       TEXT,                       -- 고친 사람의 메모(관리자끼리만)
  reply      TEXT                        -- 보낸 사람에게 보이는 답(게임의 「내 리포트」, migrations/0004_bug_reply.sql)
);
-- 설치 하나가 보낸 리포트(「내 리포트」)를 고를 때.
CREATE INDEX IF NOT EXISTS bug_reports_install ON bug_reports (install, id);

CREATE INDEX IF NOT EXISTS bug_reports_install ON bug_reports (install, created_at);
CREATE INDEX IF NOT EXISTS bug_reports_status ON bug_reports (status, id);
-- 받을 때 보내기 횟수 제한(지난 한 시간)이 표를 다 훑지 않게(migrations/0007_bug_created_at.sql).
CREATE INDEX IF NOT EXISTS bug_reports_created ON bug_reports (created_at, install);

-- 버그 리포트 스크린샷(JPEG) — 30일 지난 것은 리포트를 받을 때 지운다. 이미 있는 DB 에는 migrations/0009_bug_shots.sql.
CREATE TABLE IF NOT EXISTS bug_shots (
  id INTEGER PRIMARY KEY,          -- bug_reports.id
  created_at TEXT NOT NULL,
  data BLOB NOT NULL               -- JPEG
);
CREATE INDEX IF NOT EXISTS bug_shots_created ON bug_shots (created_at);

-- 창세기전3 플레이 시간 — 하루(한국 날짜)에 한 줄. 게임이 전투 통계에 얹어 보낸 초를 더하기만 한다(누가 · 어느 판인지는 없다).
CREATE TABLE IF NOT EXISTS play_days (
  day   TEXT PRIMARY KEY,             -- YYYY-MM-DD(받은 날, 한국 시간)
  p1    INTEGER NOT NULL DEFAULT 0,   -- 파트1 초
  p2    INTEGER NOT NULL DEFAULT 0,   -- 파트2 초
  users INTEGER NOT NULL DEFAULT 0    -- 그날 처음 보낸 게임 수(하루 이용자)
) WITHOUT ROWID;

-- 버그 리포트를 안 받을 설치 번호(migrations/0011_blocked_installs.sql).
CREATE TABLE IF NOT EXISTS blocked_installs (
  install    TEXT PRIMARY KEY,
  created_at TEXT NOT NULL
);
