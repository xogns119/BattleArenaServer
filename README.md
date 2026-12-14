# 협동 미로탈출게임

**게임 서버 프로그래밍 기말 프로젝트** · 22220690 이태훈

- GitHub : https://github.com/xogns119/co-op-maze-escape
- 기반 소스 : 실습 **배틀아레나(BattleArena)** — 6주차 서버 권위·틱 루프·TestClient + 8~10주차 MySQL·Redis·MongoDB 구조

두 명이 방 코드로 한 방에 모여, 서로 다른 출발점에서 미로를 헤쳐 나가는 2인 협동 게임입니다.
장애물을 피해 코인을 모으고, **두 사람이 모두 출구(E)에 서야** 스테이지를 클리어합니다.
한 명이라도 죽으면 그 스테이지를 둘 다 각자의 랜덤 출발점에서 처음부터 다시 시작합니다.

---

## 1. 실행 방법 (교수님 PC 기준 순서)

### ① DB 세 개를 localhost 로 켜기

| DB | 주소 |
|---|---|
| MySQL | `localhost:3306` |
| Redis | `127.0.0.1:6379` |
| MongoDB | `127.0.0.1:27017` |

### ② DB 만들기 — `sql/schema.sql` (수업의 `00_setup.sql` 과 같은 방식)

Workbench 에서 **root** 로 접속해 `sql/schema.sql` 을 처음부터 끝까지 실행합니다.
(명령줄 : `mysql -u root -p < sql/schema.sql`)

- DB `mazegame` · 테이블 `players` · `matches` · `match_results`
- 게임 서버 전용 계정 **`maze_server` / `maze-server-2026`** (SELECT · INSERT · UPDATE 권한만) — 서버는 root 를 쓰지 않습니다
- 여러 번 실행해도 됩니다 (`IF NOT EXISTS`, 판 기록은 지우지 않음)
- MongoDB(DB `mazegame` · 컬렉션 `match_logs`)와 Redis(키 `maze:rank:best`)는 미리 만들 것이 없습니다. 인덱스는 서버가 시작할 때 만듭니다.

### ③ DB 접속 설정 — `BattleArenaServer/dbsettings.json` (수업과 같은 형식)

```json
{
  "ConnectionString": "Server=localhost;Port=3306;Database=mazegame;User ID=maze_server;Password=maze-server-2026;Connection Timeout=3;",
  "Redis": "127.0.0.1:6379",
  "Mongo": "mongodb://127.0.0.1:27017/?serverSelectionTimeoutMS=3000"
}
```

②를 실행했다면 **고칠 것이 없습니다** (주소는 전부 localhost).
미리 빌드된 실행 파일 폴더(`Build/Server/dbsettings.json`)에도 같은 파일이 들어 있습니다.

> 비밀번호가 든 `dbsettings.json` 은 GitHub 에 올리지 않았습니다 (`.gitignore`). GitHub 에는 `dbsettings.sample.json` 만 있습니다.

### ④ 서버 실행

- 방법 A : `run_server.bat` 더블클릭 (미리 빌드된 `Build/Server` 실행, .NET 8 런타임 필요)
- 방법 B : `BattleArenaServer.sln` 을 Visual Studio 로 열고 **BattleArenaServer** 를 시작 프로젝트로 실행

서버 창에 아래 줄들이 보이면 DB 연결이 된 것입니다.

```
[DB] 연결 성공 — MySQL 8.4.x
[Redis] 연결 성공 — PING 0.5ms
[랭킹] Redis 에 N명 있음 (서버 시작)
[Mongo] 연결 성공 — mazegame (12ms)
[Mongo] 판 로그 N개
```

DB 가 꺼져 있어도 서버는 죽지 않습니다 (노란 글씨로 이유와 해결 방법 표시).
MySQL 이 없으면 저장 없이 게임만, Redis 가 없으면 랭킹을 MySQL 에서, MongoDB 가 없으면 판 로그만 빠집니다.

**서버 콘솔 명령** (서버 창에 입력)

| 명령 | 내용 |
|---|---|
| `rank` / `rankdb` | 랭킹 TOP 10 (Redis / MySQL) |
| `rebuild` | Redis 랭킹을 MySQL 에서 다시 채우기 |
| `who` / `rooms` | 접속자 / 열린 방 |
| `log 닉네임` | 그 사람의 최근 판 5개 (MongoDB) |
| `replay 판번호` | 그 판에 일어난 일을 시간순으로 (MongoDB, 판번호 = `matches.id`) |

저장 확인 쿼리는 `sql/check.sql` 에 있습니다 (검산 쿼리의 diff 가 모두 0 이면 트랜잭션 정상).

### ⑤ 클라이언트 2개 접속 · 플레이

`run_client.bat` 을 **두 번** 실행합니다 (또는 VS 에서 Client 프로젝트를 두 번 실행).

1. 각 창에서 `1. 새 닉네임 등록` → 닉네임 입력 (두 번째부터는 `2. 등록한 닉네임으로 접속` — 인사말에 최고 점수 · 전체 순위 · 지난 판 결과가 나옵니다)
2. 첫 번째 창 : `1. 방 만들기` → **방 코드 6자리**가 나옵니다
3. 두 번째 창 : `2. 방 코드로 참가` → 그 코드 입력 → 둘이 모이면 3초 뒤 시작
4. `WASD` 또는 방향키로 이동

다른 PC 서버에 붙을 때는 `run_client.bat 192.168.0.10` 처럼 서버 IP를 넘깁니다.

---

## 2. 게임 규칙

| 기호 | 뜻 |
|---|---|
| `@` | 나 (초록) |
| `&` | 팀원 (하늘) |
| `o` | 코인 (1개 = 10점) |
| `^` | 가시 함정 — 밟으면 사망 |
| `X` | 순찰 장애물 — 닿으면 사망 |
| `S` | 스위치 — 누군가 밟고 있는 동안 문이 열림 |
| `D` | 문 (열리면 `.`) |
| `E` | 출구 — **두 명 모두** 서 있어야 클리어 |
| `+` | 서버가 아는 내 위치 (예측과 다를 때만 보임) |

| 스테이지 | 내용 |
|---|---|
| 1 · 첫 번째 미로 | 가시 함정과 코인. 기본 미로 |
| 2 · 순찰하는 장애물 | 서버가 움직이는 장애물 `X` 3개 |
| 3 · 함께 여는 문 | 한 명이 바깥 스위치를 밟아 문을 열어 주고, 먼저 들어간 사람이 안쪽 스위치를 밟아 나머지를 들여보냅니다 |

- 사망 : 둘 다 **각자의 랜덤 출발점**에서 스테이지를 처음부터. 그 스테이지에서 먹은 코인도 원래대로
- 점수 : **클리어한 스테이지**의 코인만 인정 (코인 1개 = 10점)
- 게임 중 한 명이 나가거나 연결이 끊기면 게임이 끝나고 그때까지의 결과가 저장됩니다

### 팀 기획표와 대응

| 기획 (2인 협동, 미로탈출게임) | 서버가 하는 일 | 코드 |
|---|---|---|
| 닉네임 설정 | 닉네임 중복 확인, 등록 | `ClientSession.HandleLoginAsync` · `PlayerRepository.RegisterAsync` (UNIQUE → 1062) |
| 방 만들기 (방장 외에는 코드 입력 후 입장) | 고유한 방 입장 코드 생성·관리, 세션 연결 | `GameServer.CreateRoom` · `Room.Join/Leave` |
| 서로 다른 랜덤 출발점에서 시작, WASD 이동, 장애물 피하며 코인 획득 후 종점 도착 | 맵 동기화, 이동·장애물 충돌 판정, 종점 도착 시 클리어 이벤트 | `Room.Update` · `Room.CheckPlayerTile` · `Room.ClearStage` |
| 점수 획득 | 코인 개수로 점수 산정, 랭킹 업데이트 | `Room.Finish` → `SaveQueue` → `RankingCache.UpdateBestAsync` |
| 죽으면 해당 스테이지의 각자 랜덤 출발점에서 처음부터 | 사망 이벤트 시 게임 상태 초기화 | `Room.Kill` → `ResetStageObjects` · `ResetPositions` |

---

## 3. 강의에서 배운 내용 — 어디에 썼나

| No. | 배운 내용 | 이 게임에서 | 파일 · 함수 |
|---|---|---|---|
| 1 | TCP 서버 · 길이 머리말 패킷 · async 다중 접속 | 로그인, 방 만들기/참가, 채팅, 코인 획득·사망·클리어·결과 같은 **놓치면 안 되는 이벤트** | `PacketHelper.cs` (4바이트 길이 + JSON, `ReceiveExactAsync`) · `GameServer.StartAsync` (Accept 루프) · `ClientSession.RunAsync` |
| 2 | UDP 위치 동기화 | 조작(`MOVE`)과 상태(`STATE`·`OBJS`)를 30Hz 로 주고받음. UDP 주소는 로그인 때 받은 토큰으로 등록(`JOIN`) | `UdpServer.cs` · `Room.BroadcastStateAsync` · `Client/Network.cs` |
| 3 | 서버 권위 · 틱 루프 · 치팅 방어 · 클라 예측 | 좌표·충돌·코인·사망·문·출구 판정을 전부 서버 틱에서. 클라는 방향만 보냄. 내 캐릭터는 예측으로 바로 움직이고 `AckSeq` 로 보정 | `GameLoop.cs` · `Room.Update` · `Client/GameScreen.cs` (`Reconcile`) · `Shared/MazeMap.Step` |
| 4 | MySQL 설계 · C# 연동 · 트랜잭션 · 저장 큐 | 계정(닉네임 UNIQUE · 서버 전용 계정), 판(`matches`) · 판 결과(`match_results`) · 누적 전적. 한 판 결과를 **트랜잭션 하나**로 저장하고, 틱 루프는 **저장 큐**에 넣기만 함 | `Db/Db.cs` · `Db/PlayerRepository.cs` · `Db/MatchRepository.cs` (`SaveAsync`) · `Db/SaveQueue.cs` (Channel, 재시도 3회) · `sql/schema.sql` |
| 5 | Redis — 랭킹(Sorted Set) · 캐시 | 최고 점수 랭킹 `maze:rank:best` (MySQL 이 원본, Redis 는 빠른 사본). 비어 있거나 다시 연결되면 MySQL 에서 다시 채움, Redis 가 꺼지면 MySQL 에서 읽음 | `Cache/RedisCache.cs` · `Cache/RankingCache.cs` · 로비 `3. 랭킹 보기` · 로그인 인사의 "전체 N위" |
| 6 | MongoDB — 판 로그 · 문서 저장 | 한 판을 문서 하나로 : 참가자 결과 + **사건 타임라인**(코인·사망·문·클리어, 시각·좌표). `match_id` 로 MySQL 판과 연결 → 다시 보기 | `Mongo/MongoStore.cs` · `Mongo/MatchLog.cs` · `Mongo/MatchLogRepository.cs` · 로비 `4. 내 기록 보기` · 서버 콘솔 `log` / `replay` |

> 2번의 **보간**은 쓰지 않았습니다. 이 게임은 한 번에 한 칸씩 움직이는 격자 이동이라, 칸 사이를 그릴 수 없는 콘솔 화면에서는 보간 대신 3번의 **예측·보정**으로 조작감을 맞췄습니다.

### 배틀아레나 실습에서 그대로 가져온 구조

**6주차 (서버 권위 · 틱 루프)**

- `PacketHelper` 의 길이 머리말 송수신, `ReceiveExactAsync`
- `UdpServer` 는 **받아서 큐에 넣기만**, 판정은 `GameLoop` 틱에서
- 사람별 입력 줄 + 버퍼 상한 `MAX_PENDING = 5` (밀린 입력 폐기)
- 걸음 쿨타임 `STEP_TICKS = 4` (132ms) 과 **줄에서 하나만 꺼내기** → 속도핵 차단
- `STATE|AckSeq|...` 영수증과 클라이언트 `Reconcile()` (TestClient 그대로)
- 통계 줄 (틱 · 입력 · 거부 · 폐기)

**8~10주차 (DB)**
- `Db` (dbsettings.json 읽기 · `SELECT VERSION()` 확인 · 에러 번호별 안내) · Repository 에만 SQL 을 두는 구조 · 파라미터(`@nick`)로만 SQL 작성
- `MatchRepository.SaveAsync` 의 판 + 판 결과 + 플레이어 통계 한 트랜잭션, `SaveQueue` (Channel · 재시도 · MySQL → Redis → MongoDB 순서, 뒤 두 개 실패는 판 저장과 분리)
- 서버 전용 DB 계정 (SELECT · INSERT · UPDATE 만), `dbsettings.json` 은 GitHub 에 올리지 않음
- `RedisCache` · `RankingCache` (Sorted Set, `EnsureFilledAsync` · 재연결 시 다시 채우기)
- `MongoStore` (ping · `serverSelectionTimeoutMS=3000` · 인덱스 `uq_match_id` · `ix_player_recent`) · `MatchLog` (`[BsonElement]` · `[BsonIgnoreExtraElements]`) · 콘솔 `log` / `replay`

### 바꾸고 키운 것

| 배틀아레나 6주차 | 이 게임 |
|---|---|
| 접속자 전원이 한 맵 | **방 코드**로 2인 방 여러 개 (`Room`) |
| 20×12 빈 맵, `Math.Clamp` 로 이동 | 텍스트로 그린 **미로 3스테이지**, 벽·문 충돌 |
| 아이템 랜덤 스폰 | 맵에 놓인 **코인**, 가시, 순찰 장애물, 스위치·문 |
| 닉네임만 받음 | **등록/접속 구분 + 중복 확인** (MySQL UNIQUE, 동시 접속 차단) |
| 첫 MOVE 의 주소를 등록 | 로그인 때 받은 **토큰으로 UDP 주소 등록** + TCP 와 같은 IP 인지 확인 |
| 서버·클라가 이동 규칙을 각자 작성 | 이동 규칙을 `Shared/MazeMap.Step` 하나로 **서버·클라가 같이 씀** (예측이 서버와 어긋나지 않음) |
| 사망·재시작 없음 | 사망 시 `epoch` 를 올려 보내면 클라가 예측을 버리고 서버 위치로 맞춤 |
| 판 = 시간제 라운드, 결과 = 순위 | 판 = 방 하나의 게임, 결과 = 탈출 여부 · 도달 스테이지 · 코인 · 사망 수 (`matches` · `match_results` 칸 변경) |
| 사건 = 아이템 획득 · 선두 변경 | 사건 = 코인 · 사망 · 문 열림/닫힘 · 스테이지 시작/클리어 · 나감 |
| 로그인 = 없으면 자동 가입 | 등록 / 접속을 나눔 (기획의 "닉네임 중복 확인") |
| 여러 Task 가 같은 소켓에 동시에 Send | 세션마다 `SemaphoreSlim` 으로 전송 순서 보장 |
| TCP 핸들러가 게임 상태를 직접 수정 | 방 만들기·입장·퇴장도 `GameLoop.Post()` 로 틱 스레드에서 처리 (lock 없음) |

---

## 4. 치팅 방어 (서버 권위)

| 공격 | 막는 곳 | 결과 |
|---|---|---|
| 순간이동 (`MOVE|id|seq|5|0`) | `IntakeInputs` 방향 검사 (상하좌우 한 칸만) | 거부 |
| 남의 ID 로 이동 | 토큰으로 등록한 UDP 주소 + TCP 와 같은 IP 인지 | 거부 |
| 틀린 토큰으로 UDP 주소 가로채기 | `JOIN` 토큰 검사 | 거부 |
| 지난/중복 번호 패킷 | `seq <= LastSeq` | 거부 |
| 속도핵 (패킷 수백 개) | 걸음 쿨타임 + 하나만 꺼내기 + 버퍼 상한 | 속도 그대로, 밀린 입력 폐기 |
| 벽 통과 · 코인 위치 조작 · 점수 조작 | 좌표·코인·점수를 서버만 계산, 클라는 방향만 보냄 | 불가능 |

---

## 5. 통신 규약

### TCP 7777 — `[길이 4바이트][JSON]`

| Type | 방향 | 내용 |
|---|---|---|
| 1 LOGIN | C→S | `Nickname`, `Register`(true=새 등록) |
| 2 CHAT | C→S | 같은 방에 채팅 |
| 3 CREATE_ROOM / 4 JOIN_ROOM / 5 LEAVE_ROOM | C→S | 방 만들기 / `Code` 로 참가 / 나가기 |
| 6 RANKING_REQ / 7 RECORD_REQ | C→S | 랭킹 / 내 기록 요청 |
| 11 WELCOME | S→C | `PlayerId`, UDP 등록용 `Token` |
| 13 RESULT | S→C | 요청 실패/성공 메시지 |
| 15 ROOM_INFO | S→C | 방 코드, 참가자 |
| 31 SCORE | S→C | 점수판 `id,닉,코인,점수,사망|...` |
| 40 STAGE_START | S→C | 스테이지 번호, 이름, 맵(`Rows`) |
| 41 COIN_TAKEN / 42 PLAYER_DIED / 43 STAGE_CLEAR / 44 GAME_OVER | S→C | 게임 이벤트 |
| 45 RANKING / 46 RECORD | S→C | 목록 |

### UDP 7778

```
C→S   JOIN|플레이어ID|토큰               로그인 후 UDP 주소 등록 (JOINED 받을 때까지 반복)
C→S   MOVE|플레이어ID|시퀀스|DX|DY       방향만 (-1·0·1, 한 칸)
S→C   STATE|AckSeq|epoch|문|정지|id,닉,x,y|...
S→C   OBJS|c,코인id,x,y|...|e,0,x,y|...
```

---

## 6. 폴더 구성

```
BattleArenaServer.sln
├─ Shared/              서버·클라이언트 공용 (패킷 정의, 맵 3개, 이동 규칙)
├─ BattleArenaServer/   서버 (배틀아레나 실습 서버를 바꾸고 키운 것)
│  ├─ GameServer.cs       Accept 루프, 세션·계정·방 관리, 통계, 콘솔 명령
│  ├─ ClientSession.cs    TCP 패킷 처리 (등록·로그인·방·랭킹·기록)
│  ├─ PacketHelper.cs     길이 머리말 송수신
│  ├─ UdpServer.cs        UDP 수신 → 큐
│  ├─ GameLoop.cs         33ms 틱 루프, 입력 검사·줄 세우기
│  ├─ Room.cs             방 하나의 게임 (이동·충돌·코인·사망·문·클리어 → 저장 큐)
│  ├─ Db/                 Db · PlayerRepository · MatchRepository · RankingRepository · SaveQueue (MySQL)
│  ├─ Cache/              RedisCache · RankingCache (Redis)
│  ├─ Mongo/              MongoStore · MatchLog · MatchLogRepository (MongoDB)
│  ├─ dbsettings.sample.json
│  └─ dbsettings.json     localhost 접속 설정 (압축 파일에만)
├─ Client/              콘솔 클라이언트 (MazeClient) — 로비, 게임 화면, 예측·보정
├─ sql/schema.sql       DB · 테이블 · 서버 전용 계정 만들기
├─ sql/check.sql        저장 확인 · 검산 쿼리
├─ docs/                팀 게임 명세서
├─ Build/               미리 빌드된 서버·클라이언트 (압축 파일에만)
├─ run_server.bat · run_client.bat
└─ prompts.md           AI 사용 프롬프트
```

개발 환경 : .NET 8 · Visual Studio 2022 · MySqlConnector 2.4.0 · StackExchange.Redis 2.13.23 · MongoDB.Driver 3.14.1 · Newtonsoft.Json 13.0.3 (수업 10주차와 같은 버전)
