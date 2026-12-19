-- 버그 리포트 스크린샷 — 게임의 「스크린샷 함께 보내기」(duel-dx/System/BugReport.cs CaptureShot)가 보낸 JPEG. 리포트 표(context)에 넣으면
-- 목록을 읽을 때마다 같이 읽히고 32KB 한도도 넘는다 — 따로 된 표에 리포트 번호(bug_reports.id)로 둔다.
-- 용량만 먹으니 오래 두지 않는다: 리포트를 받을 때마다 30일 지난 것을 지운다(src/index.js postBug).
--   npx wrangler d1 execute war-of-genesis-stats --remote --file=migrations/0009_bug_shots.sql
CREATE TABLE IF NOT EXISTS bug_shots (
  id INTEGER PRIMARY KEY,          -- bug_reports.id
  created_at TEXT NOT NULL,
  data BLOB NOT NULL               -- JPEG
);
CREATE INDEX IF NOT EXISTS bug_shots_created ON bug_shots (created_at);
