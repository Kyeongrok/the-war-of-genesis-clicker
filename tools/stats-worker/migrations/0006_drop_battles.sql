-- 판 요약(battles)을 더는 받지 않는다(2026-12-15) — 게임은 어빌리티 셈(skill_stats)만 보낸다. 표와 색인을 지운다.
-- wrangler d1 execute war-of-genesis-stats --remote --file=migrations/0006_drop_battles.sql
DROP INDEX IF EXISTS battles_received;
DROP TABLE IF EXISTS battles;
-- 판 요약을 쓰던 집계 캐시(대시보드 · 오버뷰)도 지운다.
DELETE FROM cache WHERE key LIKE 'dashboard%' OR key LIKE 'overview-play%' OR key = 'top';
