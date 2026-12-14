-- ════════════════════════════════════════════════════════════
--  서버가 제대로 저장했는지 확인하는 쿼리
--  서버를 켜고 한두 판 플레이한 뒤, 한 문장씩 실행하세요.
-- ════════════════════════════════════════════════════════════
USE mazegame;

-- 1. 최근 판 5개
SELECT id, room_code, cleared, stage_reached, started_at, ended_at, end_reason
  FROM matches
 ORDER BY id DESC
 LIMIT 5;

-- 2. 가장 최근 판의 결과
SELECT p.nickname, r.score, r.coins, r.deaths
  FROM match_results r
  JOIN players p ON p.id = r.player_id
 WHERE r.match_id = (SELECT MAX(id) FROM matches)
 ORDER BY r.score DESC;

-- 3. 랭킹 TOP 10 (서버 콘솔 rankdb 와 같은 쿼리)
SELECT nickname, best_score, games_played, games_cleared
  FROM players
 WHERE games_played > 0
 ORDER BY best_score DESC, id
 LIMIT 10;

-- 4. 검산 — 저장해 둔 통계와 판 기록이 같은가? (트랜잭션이 맞다면 diff 가 전부 0)
SELECT p.nickname,
       p.total_score,
       COALESCE(SUM(r.score), 0)                 AS sum_of_matches,
       p.total_score - COALESCE(SUM(r.score), 0) AS diff,
       p.games_played,
       COUNT(r.match_id)                         AS matches_counted
  FROM players p
  LEFT JOIN match_results r ON r.player_id = p.id
 GROUP BY p.id, p.nickname, p.total_score, p.games_played;

-- 5. 결과 없는 판이 있는가? (트랜잭션이 깨졌다면 여기 나옵니다)
SELECT m.id
  FROM matches m
  LEFT JOIN match_results r ON r.match_id = m.id
 WHERE r.match_id IS NULL;
