-- 버그 리포트를 받을 때 보내기 횟수 제한(src/index.js postBug)이 「지난 한 시간」 을 created_at 으로 거른다 — 그 칸으로 시작하는 색인이 없어
-- 리포트 한 건마다 표를 통째로 훑었다(D1 은 훑은 줄을 모두 읽은 줄로 센다). (created_at, install) 색인이면 지난 한 시간 줄만 색인에서 읽는다.
--   npx wrangler d1 execute war-of-genesis-stats --remote --file=migrations/0007_bug_created_at.sql
CREATE INDEX IF NOT EXISTS bug_reports_created ON bug_reports (created_at, install);
CREATE INDEX IF NOT EXISTS mc_bug_reports_created ON mc_bug_reports (created_at, install);
