-- 어빌리티 셈을 판 하나에 한 줄(JSON)로 묶는다(2026-12-17) — skill_stats 는 판마다 평균 6.5줄 + report 색인이라
-- report 번호(36자)를 줄마다 되풀이해 D1 30MB 의 거의 전부를 차지했고, 판마다 그만큼 줄을 썼다.
-- skill_reports.skills = [[chr, ability, work, level, uses, hits, damage, kills, heal], …]. 집계는 skill_rows 뷰로 예전 꼴처럼 묻는다.
-- 차례: (1) 아래 CREATE 둘만 먼저 → (2) worker 배포 → (3) 이 파일 전체(배포 사이에 옛 worker 가 넣은 줄까지 옮기고 옛 표를 지운다).
--   npx wrangler d1 execute war-of-genesis-stats --remote --file=migrations/0008_skill_reports.sql
CREATE TABLE IF NOT EXISTS skill_reports (
  report TEXT PRIMARY KEY,
  skills TEXT NOT NULL
) WITHOUT ROWID;

CREATE VIEW IF NOT EXISTS skill_rows AS
  SELECT r.report,
         j.value ->> 0 AS chr,  j.value ->> 1 AS ability, j.value ->> 2 AS work, j.value ->> 3 AS level,
         j.value ->> 4 AS uses, j.value ->> 5 AS hits,    j.value ->> 6 AS damage, j.value ->> 7 AS kills, j.value ->> 8 AS heal
  FROM skill_reports r, json_each(r.skills) j;

INSERT OR IGNORE INTO skill_reports (report, skills)
  SELECT report, json_group_array(json_array(chr, ability, work, level, uses, hits, damage, kills, heal))
  FROM skill_stats GROUP BY report;

DROP INDEX IF EXISTS skill_stats_report;
DROP INDEX IF EXISTS skill_stats_ability;
DROP TABLE IF EXISTS skill_stats;
DELETE FROM cache WHERE key LIKE 'dashboard%' OR key = 'top';
