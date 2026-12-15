-- 전투 통계 D1 표 — wrangler d1 execute war-of-genesis-stats --remote --file=schema.sql
-- 판 요약(battles 표)은 2026-12-15 에 뺐다(전송량 · 용량을 줄이려고, migrations/0006_drop_battles.sql). 게임은 어빌리티 셈만 보낸다.

CREATE TABLE IF NOT EXISTS skill_stats (
  report  TEXT NOT NULL,          -- 게임이 판마다 만든 번호(다시 보내도 한 번만 들어가게)
  chr     INTEGER NOT NULL,       -- 쓴 인물(Chr 번호)
  ability INTEGER NOT NULL,       -- 어빌리티 번호(일반 공격은 0)
  work    INTEGER NOT NULL,       -- work 번호
  level   INTEGER NOT NULL,
  uses    INTEGER NOT NULL,
  hits    INTEGER NOT NULL,
  damage  INTEGER NOT NULL,
  kills   INTEGER NOT NULL,
  heal    INTEGER NOT NULL
);

CREATE INDEX IF NOT EXISTS skill_stats_report ON skill_stats (report);
CREATE INDEX IF NOT EXISTS skill_stats_ability ON skill_stats (ability, work);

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
