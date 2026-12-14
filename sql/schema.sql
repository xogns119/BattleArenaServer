-- ════════════════════════════════════════════════════════════
--  2인 협동 미로탈출 — 게임 서버용 DB 준비
--
--  Workbench 에서 root 로 접속한 뒤, 이 파일을 처음부터 끝까지 실행하세요.
--  (명령줄 : mysql -u root -p < sql/schema.sql)
--  몇 번을 다시 실행해도 됩니다. 이미 있는 판 기록은 지우지 않습니다.
--
--  만드는 것
--    1. 데이터베이스 mazegame
--    2. 테이블 3개 : players, matches, match_results
--    3. 게임 서버 전용 계정 maze_server   ← 서버는 root 를 쓰지 않습니다
-- ════════════════════════════════════════════════════════════

CREATE DATABASE IF NOT EXISTS mazegame DEFAULT CHARACTER SET utf8mb4;
USE mazegame;


-- ── 1. 플레이어 ─────────────────────────────────────────────
--   닉네임 중복은 UNIQUE 가 막습니다 (서버는 1062 에러를 잡아 "이미 등록된 닉네임" 으로 알려 줌)
--   best_score · total_score · games_played 등은 판 결과를 저장하는 트랜잭션에서 함께 고칩니다.
CREATE TABLE IF NOT EXISTS players (
    id             INT          AUTO_INCREMENT PRIMARY KEY,
    nickname       VARCHAR(20)  NOT NULL UNIQUE,
    best_score     INT          NOT NULL DEFAULT 0,
    total_score    BIGINT       NOT NULL DEFAULT 0,
    games_played   INT          NOT NULL DEFAULT 0,
    games_cleared  INT          NOT NULL DEFAULT 0,
    total_coins    INT          NOT NULL DEFAULT 0,
    created_at     DATETIME     NOT NULL DEFAULT CURRENT_TIMESTAMP,
    last_login_at  DATETIME     NULL,
    INDEX idx_rank (best_score DESC, id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;


-- ── 2. 판 (방 하나에서 한 게임) ─────────────────────────────
CREATE TABLE IF NOT EXISTS matches (
    id             BIGINT       AUTO_INCREMENT PRIMARY KEY,
    room_code      CHAR(6)      NOT NULL,
    started_at     DATETIME     NOT NULL,
    ended_at       DATETIME     NULL,
    cleared        TINYINT(1)   NOT NULL DEFAULT 0,
    stage_reached  INT          NOT NULL DEFAULT 1,
    end_reason     VARCHAR(50)  NOT NULL DEFAULT ''
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;


-- ── 3. 판 결과 (players ↔ matches 의 N:M 연결) ──────────────
CREATE TABLE IF NOT EXISTS match_results (
    match_id   BIGINT  NOT NULL,
    player_id  INT     NOT NULL,
    score      INT     NOT NULL,
    coins      INT     NOT NULL DEFAULT 0,
    deaths     INT     NOT NULL DEFAULT 0,
    PRIMARY KEY (match_id, player_id),
    FOREIGN KEY (match_id)  REFERENCES matches(id),
    FOREIGN KEY (player_id) REFERENCES players(id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;


-- ── 4. 게임 서버 전용 계정 ─────────────────────────────────
--   필요한 권한만 줍니다 : SELECT · INSERT · UPDATE (DELETE · DROP 없음)
--   dbsettings.json 의 User ID · Password 와 같아야 합니다.
DROP USER IF EXISTS 'maze_server'@'localhost';
CREATE USER 'maze_server'@'localhost' IDENTIFIED BY 'maze-server-2026';
GRANT SELECT, INSERT, UPDATE ON mazegame.* TO 'maze_server'@'localhost';

SHOW GRANTS FOR 'maze_server'@'localhost';
