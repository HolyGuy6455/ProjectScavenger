# ProjectScavenger

Unity 6와 Netcode for GameObjects 기반으로 제작한 멀티플레이 협동 탑다운 익스트랙션 모바일 게임 클라이언트 저장소입니다.  
로그인·로비·상점·퀘스트·파티 매칭 등 아웃게임 라이브 루프부터 4인 분대 교대 전투, 커스텀 Behavior Tree AI, 데디케이티드 서버 연동 보상 정산까지 전 과정을 구현했습니다.

## 플레이 영상

[![ProjectScavenger 플레이 영상](https://img.youtube.com/vi/WjeYGLVkmPg/maxresdefault.jpg)](https://youtu.be/WjeYGLVkmPg)

[YouTube 플레이 영상 보기 (02:48)](https://youtu.be/WjeYGLVkmPg) — 로그인 · 상점 · 퀘스트 · 육성 · 스토리 · Stage001/002 전투 · 사감 보스전 · 서버 권위 정산 · 실시간 다국어 전환

## 빌드 다운로드 (v0.1.0)

실행 가능한 릴리즈 빌드는 [GitHub Releases (v0.1.0)](https://github.com/HolyGuy6455/ProjectScavenger/releases/tag/v0.1.0)에서 받을 수 있습니다.

- **Windows**: [Windows.zip (400.5 MB)](https://github.com/HolyGuy6455/ProjectScavenger/releases/download/v0.1.0/Windows.zip) — 압축 해제 후 `ProjectScavenger.exe` 실행 (코드 서명 미포함으로 SmartScreen 경고 시 `추가 정보 → 실행`)
- **Android**: [ProjectScavenger.apk (800.7 MB)](https://github.com/HolyGuy6455/ProjectScavenger/releases/download/v0.1.0/ProjectScavenger.apk) — 다운로드 후 설치 (`출처를 알 수 없는 앱 설치 허용` 필요)
- **실행 환경**: AWS 라이브 서버(API · SignalR · NGO 데디케이티드 서버)에 실시간 연결되어 로그인부터 상점·퀘스트·파티·정산까지 동작합니다.

## 프로젝트 개요

| 항목 | 내용 |
| --- | --- |
| 개발 기간 | 2026.06 ~ 2026.12 (약 6개월) |
| 개발 형태 | 1인 프로젝트 (Unity 클라이언트 주도) |
| 엔진 / 기술 스택 | Unity 6 (`6000.3.10f1`), URP, Addressables, Netcode for GameObjects, FMOD, C# |
| 장르 / 구조 | 멀티플레이 협동 탑다운 슈터 · 익스트랙션 모바일 게임 |

## 주요 구현 영역

| 영역 | 주요 구현 기능 |
| --- | --- |
| **네트워크 · 멀티플레이** | 파티 초대·준비·매칭, 데디케이티드 서버(NGO) 동적 포트 할당, 협동 전투 동기화, 서버 권위 루팅·보상 정산 |
| **아웃게임 라이브 루프** | 로그인·계정, 상점 구매, 퀘스트 보드·보상 수령, 친구·파티 초대, 덱 편성·캐릭터 육성·계정 창고, 레드닷 |
| **인게임 전투 · AI** | 멀티캐릭터 교대 전투, 스킬·궁극기 및 조작 오버라이드, 공용 16칸 인벤토리·아이템 사용, 커스텀 BT AI |
| **데이터 · 운영 기반** | 바이너리 마스터 데이터 인코딩 및 캐싱, 번역키 기반 다국어·동적 폰트, Addressables 콘텐츠 패치 구조 |
| **기타 프로토타입 · 도구** | FMOD 사운드, URP 전투·시야 연출, 스토리 재생기, 빌드 자동화·치트·실시간 디버그 툴 |

## 핵심 코드 탐색 가이드

### 네트워크 · 파티 매칭 · 서버 권위 정산
- [NetworkPartyManager.cs](Assets/Scripts/Network/NetworkPartyManager.cs) — SignalR 파티 초대·준비·매칭 및 데디케이티드 서버 동적 포트 연결
- [MatchStartCoordinator.cs](Assets/Scripts/Network/MatchStartCoordinator.cs) — 기기별 로딩 속도 차이 대응 동시 시작 배리어 및 30초 유예 타임아웃
- [SessionLootLedger.cs](Assets/Scripts/Network/SessionLootLedger.cs) — 데디케이티드 서버 메모리 기반 세션 전리품 원장
- [NetworkGameResultSender.cs](Assets/Scripts/Network/NetworkGameResultSender.cs) — 매치 종료 결과 전송 및 서버 권위 정산 연동

### 아웃게임 UI 프레임워크 · 데이터 캐시
- [OutGameUIManager.cs](Assets/Scripts/UI/OutGameUIManager.cs) — 패널(13종)·팝업(16종) 분리 캐싱, 히스토리 스택 뒤로가기 복원, 중앙 가드
- [UserDataManager.cs](Assets/Scripts/Manager/UserDataManager.cs) — 보유 캐릭터·조합·재화·창고·퀘스트 단일 상태 캐시 및 정합성 제어

### 마스터 데이터 파이프라인 · 데이터 주도 설계
- [DataManager.cs](Assets/Scripts/Data/DataManager.cs) — 부팅 시 15종 마스터 테이블(`.bytes`) 일괄 복호화·캐싱 및 관계 연결
- [ItemUsageManager.cs](Assets/Scripts/Manager/ItemUsageManager.cs) — 기획 테이블 기능 ID 배열 기반 아이템 효과 전략 패턴
- [DataConverterEditor.cs](Assets/Editor/DataConverterEditor.cs) — XLSX ↔ TSV 양방향 동기화 및 원클릭 바이너리 변환 에디터 툴

### 인게임 멀티캐릭터 전투 · 스킬/궁극기
- [PlayerController.cs](Assets/Scripts/PlayerController.cs) — 모바일/PC 통합 입력 계층, 기본 이동·사격 및 조건부 제어권 위임 루프
- [CharacterStateManager.cs](Assets/Scripts/CharacterStateManager.cs) — 4인 분대 캐릭터별 체력·생존 상태 관리
- [PlayerSkillController.cs](Assets/Scripts/PlayerSkillController.cs) — 캐릭터별 스킬 쿨타임·잔여 사용 횟수 관리
- [PlayerInventory.cs](Assets/Scripts/PlayerInventory.cs) — 4캐릭터 공용 16칸 네트워크 인벤토리 및 슬롯 초과 방어
- [ICharacterControlOverride.cs](Assets/Scripts/ICharacterControlOverride.cs) — 특수 조작 스킬·궁극기(조준 투척, 오토바이 주행, 소나 마킹 등) 제어권 위임 인터페이스
- [BaseCharacterSkill.cs](Assets/Scripts/BaseCharacterSkill.cs) / [BaseUltimateSkill.cs](Assets/Scripts/BaseUltimateSkill.cs) — 스킬·궁극기 시전·시네마틱 연출 공통 기반 및 비정상 중단 방어

### 커스텀 Behavior Tree AI · 에디터 도구
- [AIBrain.cs](Assets/Scripts/AI/AIBrain.cs) — 서버 권한 커스텀 Behavior Tree 평가 및 블랙보드 직렬화
- [BTAction.cs](Assets/Scripts/AI/BTAction.cs) — 매 틱 루트 재평가 환경의 프레임 연속성 기반 자동 상태 초기화
- [AIStateViewer.cs](Assets/Editor/AITools/AIStateViewer.cs) — 런타임 BT 노드(SEQ/SEL/ACT) 성공·실패 상태 시각화 디버거
- [MobGroupEditorWindow.cs](Assets/Scripts/Editor/MobSpawn/MobGroupEditorWindow.cs) — JSON 몬스터 스폰 그룹 편집 및 씬 배치용 에디터 대시보드

## 디렉터리 구조

```text
Assets/
├── AddressableAssetsData/ # Addressables 그룹 · 패치 설정
├── Data/                  # 마스터 데이터 관련 에셋
├── Editor/                # 데이터 변환, AI 디버거, 빌드·검증 에디터 툴
├── GameData/              # 몹 스폰 그룹(JSON) 등 게임 데이터
├── Prefabs/               # 캐릭터·적·스킬·월드 오브젝트 프리팹
├── Resources_moved/       # Addressables 전환 마스터 데이터(.bytes) 및 리소스
├── Scenes/                # Login / Outgame / Ingame / Stage / Authoring 씬
└── Scripts/
    ├── AI/                # 커스텀 Behavior Tree (AIBrain · BTNode)
    ├── Data/              # DataManager · 마스터 데이터 스키마
    ├── Environment/       # 파괴 엄폐물 · 방폭문 · 필드 상호작용
    ├── IngameUI/          # 전투 HUD · 공용 인벤토리 · 정산 UI
    ├── Manager/           # UserDataManager · ItemUsageManager 등 코어 매니저
    ├── Network/           # NGO · 파티 매칭 · 세션 원장 · API 클라이언트
    ├── Story/             # 스토리 재생기 · 저작 런타임
    └── UI/                # 아웃게임 프레임워크 및 패널·팝업 뷰
ThirdPartyNotices/         # FMOD · 폰트 등 서드파티 라이선스 고지
```

## 실행 환경 및 참고 사항

- **Unity 버전**: `6000.3.10f1` (URP)
- **시작 씬**: `Assets/Scenes/LoginScene.unity`
- **백엔드 연동**: 계정·상점·퀘스트·파티 매칭(REST + SignalR) 및 NGO 데디케이티드 서버와 연동되는 구조이므로, 별도 서버 프로세스가 실행 중이지 않은 환경에서는 로그인 이후 라이브 기능이 동작하지 않습니다.
- **1인 개발 범위**: 클라이언트 아키텍처와 인게임·아웃게임·서버 연동 흐름을 중심으로 설계·구현했으며, 프로토타입 아트·사운드·연동 검증용 백엔드·보조 툴 구성에는 AI 도구를 병행했습니다.
- **서드파티 고지**: 포함된 외부 리소스 및 연동 코드 고지는 [ThirdPartyNotices/](ThirdPartyNotices)를 참고하세요.
