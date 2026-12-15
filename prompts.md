# prompts.md — AI 사용 기록

## 1. 사용한 AI

Claude (Anthropic)

## 2. 프롬프트

### [1] 기말 프로젝트 전체 제작

- 프롬프트 :
  > (기말프로젝트_공지.pdf 첨부, 팀 기획표 이미지 첨부)
  > 이 pdf의 내용에 맞게 과제를 제작해야돼 우리 팀이 초반에 하기로 한 게임 내용은 내가 보내준 이미지에 있어 작업 시작해줘

  첨부한 팀 기획표 이미지 내용 :

  | 2인 협동, 미로탈출게임 | 서버가 해야할 일 |
  |---|---|
  | 닉네임 설정 | 닉네임 중복 확인, 닉네임 등록 |
  | 방을 만든다. (방장을 제외한 다른 팀원들은 코드를 입력 후 들어올 수 있게 한다) | 고유한 방 입장 코드 생성 및 관리, 세션 연결 |
  | 서로 다른 랜덤 출발점에서 시작한다. wasd로 캐릭터를 움직이고, 장애물을 피하면서 코인을 획득하며 종점에 도착한다. | 맵 동기화, wasd 이동 및 장애물 충돌 판정, 종점 도착 시 클리어 이벤트 표시 |
  | 점수 획득 | 코인 개수로 점수 산정 및 랭킹 업데이트 |
  | 죽었을 경우 해당 스테이지의 각자 랜덤 출발점에서 처음부터 다시 시작한다. | 플레이어 사망 이벤트 수신 시 게임 상태 초기화 |

- AI 가 물어본 것과 내 답 :
  - 배틀아레나 소스 위치 → 다운로드 폴더의 `W6_Student.zip` (6주차 실습 소스)을 바탕으로 만들기로 함
  - 클라이언트 형태 → **C# 콘솔 클라이언트** (수업 TestClient 방식) 선택
  - NuGet 패키지 받는 방법 → AI 가 내 PC 브라우저로 nuget.org 에서 받아 빌드·테스트하도록 허용

- 결과를 어떻게 썼나 : 고쳐서 사용
  - 6주차 배틀아레나 서버(`PacketHelper`, `UdpServer`, `GameLoop`, `ClientSession`, `GameServer`)와 `TestClient` 의 구조를 바탕으로 방 코드·미로·장애물·사망 초기화·DB 저장을 붙인 코드를 AI 가 작성
  - AI 가 MySQL · Redis 를 켜고 테스트 봇 2개로 3스테이지 끝까지 플레이, 치팅(순간이동·ID 위조·속도핵), 중복 닉네임, 게임 중 연결 끊김, 사망 초기화를 확인

### [2] 최신 실습 코드(10주차)에 맞추기

- 프롬프트 :
  > (W10.zip 첨부) 이게 가장 최근 실습코드야

- 결과를 어떻게 썼나 : 고쳐서 사용
  - DB 부분을 10주차 구조로 다시 작성 : `Db` · `PlayerRepository` · `MatchRepository` · `RankingRepository` · `SaveQueue` / `RedisCache` · `RankingCache` / `MongoStore` · `MatchLog` · `MatchLogRepository`
  - `dbsettings.json` 형식(`ConnectionString` · `Redis` · `Mongo`), 서버 전용 DB 계정(`sql/schema.sql`), 서버 콘솔 명령(`rank` · `rankdb` · `rebuild` · `log` · `replay`), 패키지 버전을 수업과 같게 맞춤
  - AI 가 다시 테스트 : 3스테이지 클리어 저장, 검산 쿼리 diff 0, Redis 끄기 → MySQL 랭킹 → 다시 켜면 Redis 다시 채움

### [3] 솔루션 이름 바꾸기

- 프롬프트 :
  > 제목이 CoopMazeEscape 아니야 BattleArenaServer로 수정해줘

- 결과를 어떻게 썼나 : 그대로 사용
  - 솔루션 `BattleArenaServer.sln`, 서버 프로젝트·폴더 `BattleArenaServer` (실습 서버 폴더를 그 자리에서 고친 기록이 남도록), 압축 파일 이름 변경

### [4] 제출 조건 확인

- 프롬프트 :
  > 너가 준 폴더만 제출하면 제출조건 충족이야?

- 결과를 어떻게 썼나 : 그대로 사용
  - 공지의 제출 조건과 비교해 확인, GitHub main 에 새로 올라온 README 수정 위로 커밋을 다시 올림, 이 파일에 프롬프트 [3] · [4] 추가

## 3. 내가 고친 부분

git commit -am "prompts.md 수정"
git push origin main
