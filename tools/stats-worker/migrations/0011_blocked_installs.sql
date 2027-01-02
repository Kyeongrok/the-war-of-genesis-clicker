-- 버그 리포트를 안 받을 설치 번호 — POST /v1/bug 가 403 으로 돌려보낸다(창세기전3 · 마그나카르타). 다시 돌려도 괜찮다.
--   npx wrangler d1 execute war-of-genesis-stats --remote --file=migrations/0011_blocked_installs.sql
-- 막기: INSERT OR IGNORE INTO blocked_installs (install, created_at) VALUES ('<설치 번호>', datetime('now'));
-- 풀기: DELETE FROM blocked_installs WHERE install = '<설치 번호>';
CREATE TABLE IF NOT EXISTS blocked_installs (
  install    TEXT PRIMARY KEY,
  created_at TEXT NOT NULL
);
