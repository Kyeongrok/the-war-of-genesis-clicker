-- 차례: 이 파일 → worker 배포(표가 없으면 플레이 시간을 얹은 통계가 500 이 된다). 다시 돌려도 괜찮다.
--   npx wrangler d1 execute war-of-genesis-stats --remote --file=migrations/0010_play_days.sql
-- 창세기전3 플레이 시간 — 하루(한국 날짜)에 한 줄. 게임이 전투 통계에 얹어 보낸 초를 더하기만 한다(누가 · 어느 판인지는 없다).
CREATE TABLE IF NOT EXISTS play_days (
  day   TEXT PRIMARY KEY,             -- YYYY-MM-DD(받은 날, 한국 시간)
  p1    INTEGER NOT NULL DEFAULT 0,   -- 파트1 초
  p2    INTEGER NOT NULL DEFAULT 0,   -- 파트2 초
  users INTEGER NOT NULL DEFAULT 0    -- 그날 처음 보낸 게임 수(하루 이용자)
) WITHOUT ROWID;
