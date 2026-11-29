# OnlineService

## 멀티플레이 UI — 현재 진입 흐름

`StartScene`의 기존 온라인 버튼을 `OnlinePreGameEntry`가 실행 시 연결한다.
`Resources/OnlinePreGame.prefab`은 시작 씬의 접속·방 만들기·방 목록·비밀번호 입력만 담는다.
Prefab Mode에서 `Screens_1920x1080`의 `01_Connect`~`05_Password`를 수정한다.
방 목록 행은 `04_RoomList/Templates/RoomRowTemplate`을 사용한다.
온라인 대기실 UI는 `Assets/Scenes/LobbyScene.unity`에서 관리한다. 기존 대기실 컨트롤을 재사용하고,
방 이름·코드·복사·친구 초대·안내는 `LocalLobbyCanvas/OnlineRoomDetails`에 있다 (로컬에서는 숨김).

- 연결, 방 만들기, 방 목록, 코드·비밀번호 입력은 모두 `StartScene`에서 진행한다. 생성 또는 참가가 성공한 뒤에만 공용 `LobbyScene`으로 이동한다.
- 온라인 입장은 `LobbyScene`에 배치된 모드 카드, 맵 선택, 플레이어 카드, 규칙 표시, 하단 버튼을 직접 사용한다. 온라인 전용 추가 표시는 방 이름·코드·복사·초대·상태만이다. 로컬 화면은 그대로 유지한다.
- 온라인의 '내 입력'으로 키보드 또는 게임패드를 선택하면 방장이 요청자의 기기 종류만 갱신한다. 선택 결과는 모두의 화면에서 해당 플레이어 카드 우상단에 표시한다. 실제 입력 처리와 준비 조건은 변경하지 않는다.
- 비밀번호 잠금 아이콘과 입력 팝업을 표시하며, 입력한 비밀번호는 방장이 참가 등록 전에 확인한다.
- 대기실에서 방 코드 복사, 준비/취소, 팀 선택, 방 설정 확인을 지원한다. 방장은 모드·맵 및 팀전 방식을 변경할 수 있다.
- 참가자의 하단 버튼은 게임 시작 대신 자기 준비를 변경하며, 방 설정은 읽기만 할 수 있다.
- 친구 초대는 방 코드를 복사해 전달하는 방식이다. 스토어 친구 초대는 연결하지 않는다.
- 정원이 차고 준비 조건을 만족하면 방장만 게임을 시작할 수 있다. 시작 시 같은 연결을 유지하며 챔피언 픽과 인게임으로 넘어간다.
- 챔피언 픽에서는 방장도 캐릭터 확정 후 별도로 준비해야 한다. 준비 완료는 취소할 수 없고, 전원 준비 후 5초가 지나면 자동 시작한다. 선택 시간 초과 시 미선택 캐릭터만 무작위로 정하고 준비 상태는 변경하지 않는다.
- 온라인 로비 프로토콜 버전은 4다. 기존 더미 포함, 동일 프로토콜 버전끼리만 접속할 수 있다.

Photon Fusion **2.1.4 / Host Mode**를 사용하는 방·대기실 서비스 계층이다. 방 생성, 방 목록 구독, 지정 방 참가, 참가자·준비 상태·팀·방 설정 동기화까지 제공한다. Photon Cloud는 방 검색과 연결 중계를 담당하고 방장 프로세스가 대기실 상태를 검증한다. 별도 전용 서버를 배포하는 구성은 아니다.

`Runtime/` 서비스 계층은 씬·패널·프리팹을 생성하지 않으며 생성자만으로 접속하지 않는다. 현재 폴더 바로 아래의 UI/애플리케이션 계층이 서비스 수명, Runner 프리팹 인스턴스, 화면 및 씬 전환을 관리한다. 기존 게임/캐릭터/잡기 로직은 변경하지 않는다.

## 화면 코드와 에셋

| 파일 | 역할 |
| --- | --- |
| OnlinePreGameEntry.cs / OnlinePreGameView.cs | StartScene 진입, 접속 수명, 방 생성·참가, 씬 전환 |
| OnlinePreGameRow.cs | 공개 방 목록 한 행 |
| OnlineLobbyDetails.cs | LobbyScene의 온라인 방 정보·복사·초대·안내 |
| LobbySceneUIController.cs (Assets/Scripts/UI) | 공용 대기실 UI와 온라인 권한에 따른 조작 |
| OnlineLobbyRunner.prefab | 접속별 Fusion Runner |
| OnlineDebugHost.cs | 선택적으로 실행하는 디버그 더미 |

이전 독립 방 목록/대기실 씬과 생성 도구는 제거했다. StartScene 방 목록과 공용 LobbyScene이 각각의 역할을 맡는다.
`OnlineCodeChanges.patch`는 이전 씬 기반 구현의 역사적 참고본이며 적용하지 않는다.

## 화면 통합 검증 — 2026-11-23

- Unity 6000.3.18f1 전체 C# 컴파일 및 개발용 Windows Player 빌드: 성공, 빌드 오류 0개.
- 기존 서비스 검증: 26/26 통과. 이 환경에는 .NET SDK가 없어 Unity의 Roslyn/Mono로 같은 소스와 실제 Photon SDK를 컴파일·실행했다.
- 실제 Photon Cloud, 동일 PC의 별도 Host/Guest Player 프로세스: 방 생성, 공개 목록 조회, 목록 선택 참가, 두 프로세스의 참가자/설정 스냅샷 일치, 준비 상태 공유 확인.
- 세 번째 별도 Player 프로세스: 정원 2명인 방의 참가 거절 및 목록 복구 확인.
- 방장 퇴장: 참가자 Offline 전환과 대기실 상태 제거 확인.
- 결과: Temp/OnlineValidation/Evidence2의 host-passed.txt, guest-passed.txt, full-passed.txt 및 JSON 스냅샷. Temp는 Git 추적 대상이 아니다.
- 검증 전용 스크립트는 검증 후 제거한다. 물리적으로 다른 기기·외부 네트워크 및 실제 4인 팀전 접속은 이번 실접속 검증에 포함하지 않았다. 팀 정원과 두 팀 모드의 데이터 보존은 기존 서비스 검증으로 확인했다.
- 방 생성은 커스텀 로비인데 기존 조회는 기본 ClientServer 로비였던 불일치를 실접속에서 발견해 수정했다.

확인한 자료: 설치된 uGUI의 UICanvas.md, script-CanvasScaler.md, UIBasicLayout.md, EventSystem.md, InputModules.md, script-ScrollRect.md, Input System의 InputSystemUIInputModule 소스, [Photon 방 검색 문서](https://doc.photonengine.com/fusion/v2/manual/connection-and-matchmaking/matchmaking), [Photon Runner 문서](https://doc.photonengine.com/fusion/v2/manual/network-runner).

## 작업 위치

- 온라인 관련 변경은 `dev/PhotonFusion`에서 진행한다.
- 새 스크립트·에셋·문서는 모두 `Assets/Scripts/OnlineService/` 아래에 둔다.
- `Runtime/`: 화면과 독립적인 서비스, 상태·규칙, Fusion 어댑터.
- `ThirdParty/Photon/`: 설치된 SDK. 이 구현에서는 수정하지 않았다.
- `Validation~/`: Unity가 가져오지 않는 독립 검증 도구. 네트워크·씬 객체 없이 실행한다.

## 외부에서 연결할 지점

`OnlineLobbyService`와 `PhotonFusionTransport`는 일반 C# 클래스다. `OnlinePreGameView`가 수명을 관리하며, **Unity 메인 스레드**에서 호출한다.

```csharp
using System;
using Fusion;
using YutArena.Online;

// acquireUnusedRunner는 외부에서 준비한 미사용 Runner를 반환하는 함수다.
// 여기에는 GameObject나 컴포넌트를 생성하는 구현을 포함하지 않는다.
OnlineLobbyService BuildService(Func<NetworkRunner> acquireUnusedRunner)
{
    var options = new OnlineOptions
    {
        AppVersion = "indie-go-lobby-v1",
        Region = "kr",
        LobbyName = "indie-go",
        ConnectionTimeoutSeconds = 30,
        ForceRelay = false
    };
    var transport = new PhotonFusionTransport(acquireUnusedRunner, options);
    return new OnlineLobbyService(transport, options.ConnectionTimeoutSeconds);
}
```

Fusion Runner는 종료/실패 후 재사용할 수 없다. 목록 접속에서 방 생성/참가로 전환할 때도 기존 연결을 종료하므로 공급자는 **접속마다 다른 미사용 Runner**를 반환해야 한다. 서비스는 `Shutdown(destroyGameObject: false)`로 네트워크만 종료한다. `PhotonFusionTransport.RunnerReleased` 이벤트 이후 객체 정리는 외부 소유자가 담당한다. 공급 함수 자체의 객체 생성 정책도 외부 계층의 책임이다. 현재 화면 연결에서는 `OnlinePreGameView`가 접속마다 미사용 Runner 프리팹을 생성하고 반환된 Runner를 정리한다.

App ID는 설치된 `PhotonAppSettings`에서 읽고, 그 설정의 복사본에 리전·AppVersion을 적용한다. 원본 설정 에셋은 수정하지 않는다. 모든 플레이어의 App ID, AppVersion, 리전, LobbyName이 같아야 서로의 방을 찾을 수 있다. `ForceRelay = true`이면 직접 연결을 시도하지 않고 Photon Relay를 사용한다.

## API

| 호출 | 동작 |
| --- | --- |
| `BrowseRoomsAsync(token)` | Photon `SessionLobby.Custom`의 동일 LobbyName에 접속하고 변경 목록을 구독 |
| `CreateRoomAsync(request, token)` | UUID 식별자로 Host 방 생성, 방장 포함 2~4명 |
| `JoinRoomAsync(room.SessionId, nickname, token)` | 특정 방에 Client로 참가하고 방장의 등록 확인까지 대기 |
| `LeaveAsync()` | 접속 종료 및 목록·대기실 상태 초기화 |
| `SetReady(bool)` | 자신의 준비 상태 요청; 방장은 항상 준비 상태 |
| `SetTeam(1 또는 2)` | 팀전에서 자신의 팀 변경 요청; 팀당 최대 2명 |
| `SetNickname(string)` | 자신의 닉네임 변경 요청 |
| `UpdateRoomSettings(settings)` | 방장이 게임 설정·전체 팀 배정 변경 |
| `RequestLobbySync()` | 최신 대기실 상태 재요청 |
| `DisposeAsync()` | 접속 종료 및 콜백 구독 해제 |

```csharp
// 각 예시는 별도의 화면 동작에서 호출한다.
await service.BrowseRoomsAsync(token);

await service.CreateRoomAsync(new CreateOnlineRoom
{
    RoomName = "같이 할 사람",
    Nickname = "방장",
    Settings = LobbyRules.DefaultSettings(playerCount: 4, teamMode: true)
}, token);

// 방 생성 대신, 목록에서 선택한 방에 참가하는 경우:
await service.JoinRoomAsync(selectedRoom.SessionId, "참가자", token);
```

방 목록은 `RoomsChanged`로 전달되는 **전체 교체 목록**이다. 방 이름은 중복할 수 있고 실제 참가는 고유 `SessionId`로 한다. `CanJoin`은 목록 시점의 참고 값이다. 클릭 직후 방이 가득 차거나 사라질 수 있으므로 `JoinRoomAsync`의 실패도 처리해야 한다. 참가 실패 시 새 방을 자동 생성하지 않는다. 방을 생성하거나 참가한 상태에서는 먼저 `LeaveAsync`를 호출해야 다른 방이나 목록으로 이동할 수 있다.

## 이벤트와 데이터

- `StateChanged`: 접속 진행 상태. `InLobby`는 유효한 대기실 스냅샷을 확보한 뒤 발생한다.
- `RoomsChanged`: 방 목록 변경. 퇴장 시 빈 목록을 전달한다.
- `LobbyChanged`: 참가자/게임 설정 변경. 퇴장·접속 종료 시 `null`을 전달한다.
- `Error`: 접속 실패 또는 비동기 요청 거절. 구독자의 예외는 내부 상태 변경을 중단시키지 않는다.

`Rooms`는 읽기 전용이고 `Lobby` 및 이벤트의 대기실 데이터는 복사본이다. `OnlineLobbyPlayer.connectionId`는 Fusion 연결 ID이며, 게임의 `PlayerSlot`과 다르다. `slot`은 1부터 시작하는 게임 참가자 자리다. 다른 참가자가 퇴장해도 기존 자리 번호를 유지하고 다음 참가자가 빈 자리를 채운다.

클라이언트의 `SetReady`, `SetTeam`, `SetNickname` 반환은 전송 완료를 뜻한다. 실제 적용은 `LobbyChanged`, 거절은 `Error`로 확인한다. 네트워크 요청에 임의의 대상 플레이어 ID를 넣지 않으며, 방장은 Fusion이 전달한 발신자 ID로 대상자를 결정한다. 방 설정은 방장만 바꿀 수 있다.

방 정원은 생성 시 고정된다. 인원·팀·게임 설정 변경 시 모든 참가자의 준비를 해제하며, 방장은 준비 상태를 유지한다. 팀전은 기존 `TeamMode1`(2인 1조)과 `TeamMode2`(2대2), `playerTeams`를 보존한다. 전체 팀이 꽉 찬 경우 방장이 `UpdateRoomSettings`에 새 `playerTeams` 배열을 전달해 서로의 자리를 바꾸는 팀 배정을 할 수 있다.

`Lobby.CanStart`는 정원 충족, 전원 등록, 참가자 준비, 팀전 2:2 배정을 검사한다. `Lobby.ToGameStartSettings()`는 이 조건을 충족한 상태에서 기존 게임 설정으로 변환한다. **게임 시작·씬 전환·게임 중 동기화는 수행하지 않는다.**

## 실패·수명 정책

접속 메서드는 `CancellationToken`을 받으며 기본 30초 제한이 있다. 취소/실패 시 부분 연결과 상태를 정리한다. 여러 접속 작업을 동시에 요청하면 `Busy` 오류를 반환한다. 진행 중인 작업을 끝내려면 그 작업의 토큰을 취소하고 작업이 끝날 때까지 기다린 후 `LeaveAsync`/`DisposeAsync`를 호출한다. 토큰은 접속 작업에만 적용되며, 이미 성공한 연결을 이후 자동 종료시키지는 않는다.

방장 퇴장/연결 해제 시 대기실 연결을 종료하고 `Offline`으로 돌아간다. 방장 이전, 자동 재접속, 계정 인증, 친구·초대, 게임 중 재참가/복구는 이번 범위에 없다. 일반 참가자는 방이 열려 있고 빈 자리가 있으면 다시 참가할 수 있으며 새로운 연결 ID로 빈 자리를 배정받는다.

대기실 데이터는 작은 버전별 JSON 메시지를 Fusion reliable stream으로 전달한다. 별도 네트워크 프리팹이나 위빙할 NetworkBehaviour가 필요 없다. 참가 요청에는 프로토콜 표식을 사용하고, 크기 제한·요청 빈도 제한·설정 검증·증가하는 스냅샷 버전으로 잘못된 요청과 오래된 상태를 차단한다. 이 표식은 계정 인증 수단이 아니다. Host Mode의 방장은 신뢰 대상이다.

## 검증

PowerShell에서 다음을 실행한다. .NET 10 SDK와 현재 프로젝트에서 한 번 컴파일된 Photon SDK가 필요하다. Unity 설치 위치가 다르면 `-UnityEditorDirectory`로 지정할 수 있다.

```powershell
& './unity/INDIE-GO/Assets/Scripts/OnlineService/Validation~/Run-Validation.ps1'
```

검증은 설치된 실제 Fusion DLL을 참조해 어댑터를 포함한 코드를 컴파일하고, 메모리 전송 계층으로 서비스 동작을 검증한다. 게임 오브젝트, 테스트 씬, 실제 Photon 방을 만들지 않는다. 아래 화면 통합 검증과 구분한다. 다른 물리 기기·서로 다른 외부 네트워크·Relay 강제 사용은 별도 검증이 필요하다.
