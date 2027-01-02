# 온라인 챔피언 픽 → 인게임 변경점

작업 브랜치: `dev/PhotonFusion`. 기존 `ChampionPickScene`과 `InGameScene` 및 해당 씬의 Canvas/버튼을 재사용한다. 씬·프리팹·빌드 설정·Photon SDK는 수정하지 않는다.

대기실 전원 준비 → 방장이 시작/방 닫기/맵 확정 → 전원 픽 씬 로딩 → 방장이 확정·취소·랜덤 픽 처리 → 전원 픽 확정 또는 제한시간 종료 → 전원 인게임 로딩 → 방장 판정·참가자 복제. 2인 1조의 조작자는 사람 슬롯, 조작 대상은 팀 캐릭터 슬롯이다.

## 승인된 외부 스크립트 — 수정 전 / 수정 후

아래 코드는 변경의 핵심만 발췌했다. 각 파일의 상세 추가·삭제 내용은 저장소의 Git 변경분에서 볼 수 있다.

### CharacterSelectController.cs

**전:** 각 PC가 로컬 장치별 입력을 받고, 자체 제한시간 후 개별적으로 캐릭터를 확정했다.

```csharp
if (LocalSelectionInput.SharedInputAvailable)
    remainingTime = Mathf.Max(0f, remainingTime - Time.unscaledDeltaTime);
ProcessInputs();
```

**후:** 온라인이면 자신의 좌석만 입력하고 방장 선택 상태를 적용한다. 최종 메시지를 받은 후에만 기존 로딩 패널을 연다. 로컬 분기는 그대로 둔다.

```csharp
if (OnlineMatchSession.Current is OnlineMatchSession match)
{
    UpdateOnline(match);
    return;
}
// UpdateOnline: 최종 확정이 도착한 경우
CharacterSelectionResult.Set(match.Picks, final, playerCount);
```

### TestGameManager.cs

**전:** 각 인게임 씬은 플레이어/말을 초기화하고 준비되는 즉시 첫 턴을 실행했다.

```csharp
playerManager.SetupPlayers(settings);
// 로딩 패널 닫힘 확인 후
turnManager.StartFirstTurn();
```

**후:** 온라인 닉네임을 전달하고, 각 PC는 로딩 종료만 알린다. 전원 준비 신호가 도착한 뒤 방장만 기존 첫 턴 메서드를 실행한다. 온라인에서 로컬 공유 입력 장치를 기다리느라 경기를 멈추지 않는다.

```csharp
playerManager.SetupPlayers(settings, OnlineMatchSession.Current?.Names);
// 로딩 패널 닫힘 확인 후
if (OnlineMatchSession.Current is OnlineMatchSession match)
{
    match.AttachGame(this, turnManager, playerManager, winConditionManager);
    yield break;
}
turnManager.StartFirstTurn();
```

### TestTurnManager.cs

**전:** 윷·말 이동 호출은 공유 입력 장치 조건을 통과하면 그 자리에서 판정했다.

```csharp
if (!LocalSelectionInput.SharedInputAvailable) return;
```

**후:** 인게임 요청은 방장에게 보내고, 방장이 해당 참가자의 슬롯·턴 번호·행동 버전을 검증한 뒤 기존 함수로 판정한다. 참가자는 `ApplyOnlineTurn`에서 결과와 턴 상태를 읽어 기존 HUD 이벤트에 전달한다. 온라인 타이머는 `Time.unscaledDeltaTime`으로 진행한다.

```csharp
var match = OnlineMatchSession.Current;
if (match != null && !match.ExecutingAuthority)
{
    match.Board?.Request(OnlineMatchKind.Move, pieceId, (int)chosenResult);
    return;
}
if (match == null && !LocalSelectionInput.SharedInputAvailable) return;
```

### InGamePieceDebugController.cs

**전:** 로컬의 현재 슬롯에 배정된 키보드/패드로 던지기를 받았다. 말 애니메이션은 그 PC에서 발생한 이동 이벤트로만 재생됐다.

```csharp
LocalSelectionInput.Poll(playerManager.ActivePlayers.Count);
// 로컬 공유/개별 입력 장치를 검사해 turnManager.RequestThrow() 호출
```

**후:** 온라인은 내 차례인 PC에서만 던지기 입력을 보낸다. 받은 말 경로는 기존 이동 연출로 재생한다.

```csharp
if (match.CanLocalThrow &&
    (GameInput.Pressed(GameAction.Throw) ||
     (Gamepad.current != null && GameInput.Pressed(GameAction.Throw, Gamepad.current))))
    turnManager.RequestThrow();

// 기존 HandleVisualMoveResolved 연결을 그대로 사용
internal void PlayOnlineMove(int playerId, IReadOnlyList<int> pieceIds, IReadOnlyList<BoardTileId> path) =>
    HandleVisualMoveResolved(playerId, pieceIds, path);
```

### PlayerRuntimeData.cs

**전:** 좌표·상태는 로컬의 `MoveTo`, `SetGoal`, `SetCaptured` 등의 규칙 호출로 갱신했다.

**후:** 참가자용 복제 경로는 상태만 복사한다. 잡기·패시브·보너스 규칙을 참가자가 다시 실행하지 않는다. 업기 연결은 모든 말 위치를 복사한 후 소유자 ID와 말 ID로 다시 맞춘다.

```csharp
CurrentTileId = data.tile;
PreviousTileId = data.previous;
State = data.state;
cc.Clear();
foreach (var effect in data.cc) cc.Add(effect);
```

### InGameUIManager.cs

**전:** 말 소유 캐릭터를 기준으로 턴을 강조하고 현재 PC의 점수를 읽었다.

```csharp
RefreshTurnHighlights(player);
return winConditionManager.GetEscapeCount(team);
```

**후:** 턴 강조는 조작 대상 캐릭터 슬롯으로 표시한다. 2인 1조에서는 자기 팀 캐릭터 이름에 ‘(나)’를 붙인다. 공용 윷 버튼은 유지한다. 온라인에서는 공용 HUD의 대기 말·스킬·SP를 각 PC의 자기 캐릭터(2인 1조는 자기 팀 캐릭터)로 고정하며, 자기 차례에만 조작할 수 있다. 다른 참가자 패널의 말·스킬 표시는 숨기고 공개 정보인 이름·캐릭터·팀·점수·턴 강조는 유지한다. 참가자의 이스케이프 점수도 기존 승리 조건 매니저에 동기화한다.

```csharp
RefreshTurnHighlights(currentPlayer);
// 방장이 보낸 이스케이프 점수는 ApplyOnlineWinState에서 승리 조건 매니저에 반영
return winConditionManager.GetEscapeCount(team);
```

## Character 내부 스크립트

| 파일 | 수정 전 | 수정 후 |
| --- | --- | --- |
| ActiveSkillButtonController.cs | 버튼이 해당 PC의 스킬을 직접 실행 | 로컬은 기존대로, 온라인은 자기 턴에만 버튼을 노출하고 확정한 시전자·대상을 방장에게 요청 |
| CharacterPieceInteractionController.cs | 공유 입력 장치/턴 단계가 맞으면 말과 목적지 선택 | 온라인은 자신의 차례에서만 선택과 네비게이션을 활성화 |
| CharacterSkillRegistry.cs | 턴 이벤트로 SP·쿨다운·패시브 갱신 | 방장만 룰을 실행하고 참가자는 방장이 보낸 SP·쿨다운을 저장 |

```csharp
// ActiveSkillButtonController: 온라인이면 아래 요청 후 종료, 로컬은 기존 TryUseActive 호출.
if (YutArena.Online.OnlineMatchSession.Current is YutArena.Online.OnlineMatchSession match)
    return match.Board?.Request(YutArena.Online.OnlineMatchKind.Skill,
        request.CasterPieceId, request.TargetPlayerId, request.TargetPieceId, (int)request.SelectedYutResult) == true;
```

## OnlineService 내부

| 파일 | 역할 |
| --- | --- |
| OnlinePreGameView.cs | 기존 준비 완료 안내를 실제 경기 시작으로 변경하고 Runner 수명을 씬 전환과 분리 |
| OnlineMatchSession.cs (신규) | 경기 ID, 고정 좌석, 캐릭터 선택/게임 로딩 배리어, 종료 |
| OnlineBoardSync.cs (신규) | 방장 검증, 순서가 있는 전체 게임 상태 복제, 이동·윷·스킬 표시 |
| Runtime/OnlinePickAuthority.cs (신규) | 확정, 취소, 시간 종료 픽, 2인 1조/2대2 픽 제약 |
| Runtime/OnlineModels.cs | 통신 버전과 경기 패킷 정의 |
| Runtime/OnlineLobbyService.cs | 기존 인증된 연결로 경기 메시지를 전달 |
| Runtime/PhotonFusionTransport.cs | 시작 후 신규 입장 차단, 방장→참가자의 상태 패킷 허용 크기 확장; 참가자 입력 제한 유지 |
| Validation~/Program.cs | 2인 1조, 2대2, 확인되지 않은 참가자/위조된 경기 메시지 테스트 |

## 범위와 검증

- 클래식은 자신의 모든 말 완주, 이스케이프는 목표 탈출 점수와 제한 턴 순위, 킬 더 킹은 HP 전투 및 탈락/서든데스라는 각각의 모드별 승리 규칙을 사용한다. 온라인 방장은 선택한 모드의 로컬 규칙을 그대로 실행한다. 킬 더 킹의 HP, 방패, 아이템 종류·위치·소지품, 탈락, 통계와 서든데스 상태를 참가자의 기존 매니저에 복제한다.
- 경기 완료 후 기존 결과창의 대기실 버튼으로 같은 방에 돌아간다. 방장은 준비 상태를 초기화하고 대기실에 돌아올 때 입장을 다시 연다. 방장이 남아 있는 경기에서는 참가자의 이탈을 기존 팀 탈락 규칙으로 처리한다. 방장 연결 종료와 경기 준비 중 이탈은 경기 종료로 처리하며 자동 재접속과 방장 이전은 미구현이다.
- 통신 버전이 달라졌으므로 참가자 모두 같은 코드로 빌드해야 한다.
- Unity 6000.3.18f1 재컴파일: 오류·경고 0개. Unity의 JsonUtility로 말 상태/CC, 턴·알림·스킬 패킷 왕복 확인.
- 당시 가상 전송 검증 31/31 통과(.NET 9, 프로젝트의 타깃 버전 옵션 사용). 실제 Photon Cloud 검증 결과는 아래에 추가했다.


## 공용 UI 재검토 (2026-12-21)

- `LobbyScene`의 `StartGameBtn`은 방장용으로 유지한다. 게스트에게만 같은 `FooterActions` 아래 오른쪽에 `TemporaryOnlineReadyButton`을 복제해 준비/취소 버튼으로 사용한다.
- 플레이어 카드마다 `TemporaryOnlinePlayerStatus`를 카드 가운데 빈 영역에 생성해 닉네임, 참여/준비 상태와 각 참가자가 선택한 키보드/게임패드를 표시한다. 기존 기기 아이콘과 내 입력 선택 버튼을 재사용하고, 팀 색상 텍스트와 팀 변경 버튼은 원래 위치에 유지한다.
- 카드마다 상태 텍스트 바로 아래에 `TemporaryOnlineKickButton`(추방)을 추가한다. 방장의 화면에서 등록된 다른 참가자 카드에만 표시하며, 해당 연결 ID를 서버에서 끊어 자리를 비운다.
- 기존 `OnlineRoomDetails`(방 이름, 코드, 복사/초대)와 `ChampionPickScene`에 이미 있던 `OnlineReadyButton`은 재사용한다. 원본 씬과 프리팹에는 변경이 없다.
- 공용 조작 HUD는 온라인에서 자기 캐릭터의 데이터만 보여준다. 2인 1조는 참가자 번호로 자기 팀 캐릭터를 찾고, 일반 모드는 자기 캐릭터 번호를 사용한다. 상대 턴에도 자기 말·스킬·SP는 표시하고 입력만 차단한다. 스킬 결과는 기존 `SkillUseCompleted`와 성공/실패 UI 이벤트로 전달한다.
- 방 정원은 온라인 방 생성 시 정해진다. 대기실에서 로컬과 동일한 세부 모드·턴·말 개수·이스케이프 목표·킬 더 킹 HP를 방장이 편집할 수 있다. 프로토콜 5에서는 이전 빌드와 같은 방에 입장할 수 없다.
- `OnlineParityVerification.RunBatch`는 Unity에서 실제 로비 및 인게임 씬을 임시로 열어 원본 UI 위치, 준비/추방 버튼의 배치 및 권한, 방 코드와 각 기기 표시, 서로 다른 말/스킬/SP를 가진 참가자의 자기 캐릭터 HUD 및 입력 차단을 검사한다. `KtkBoardItemVerification.RunBatch`에는 킬 더 킹 상태와 인벤토리의 JSON 왕복 검사도 포함한다.

## 실제 Photon Cloud 검증 (2026-12-21)

Unity 6000.3.18f1 Windows 개발 빌드를 사용하여 한 PC에서 독립된 실행 프로세스 세 개를 순차 참가시켰다. Photon Cloud 한국 리전의 비공개 비밀번호 방에서 방장, 추방 대상, 교체 게스트가 기존 타이틀·대기실·캐릭터 선택·인게임 씬을 사용했다.

| 모드 | 실제 경기 결과 | 방장/게스트 윷 던지기 요청 | 검증 결과 |
| --- | --- | --- | --- |
| 클래식 | 31턴, TeamB의 말 4개 전체 완주 | 20 / 26 | 통과 |
| 이스케이프 | 6턴, TeamB 탈출 점수 2 달성 | 3 / 3 | 통과 |
| 킬 더 킹 | 10라운드 제한 종료, TeamA 승리 (HP 1:0) | 15 / 14 | 통과 |

- 세 모드에서 방 번호·닉네임·준비·기기 선택 상태가 일치했다. 방장만 추방 버튼을 볼 수 있었고, 버튼을 눌렀을 때 추방 대상의 실제 Fusion 연결이 종료되어 타이틀로 돌아갔다. 이후 같은 방에 교체 게스트가 입장했다.
- 양쪽 화면의 공용 HUD는 자신의 대기 말 수·말 이미지·활성 스킬·SP만 표시했다. 상대 패널의 개인 말·스킬 UI는 숨겨졌고 상대 차례에는 조작할 수 없었다. 클래식에서는 스킬 및 SP 비활성화도 확인했다.
- 두 참가자가 종료 시점의 말 위치·스택·SP·탈출 점수·순위를 비교했다. 킬 더 킹에서는 양쪽의 팀별 HP·보호 효과·보드 아이템·통계 및 라운드 상태도 일치했다. 세 경기 모두 기존 결과창 대기실 버튼으로 원래 방에 복귀했다.
- `Validation~/Run-Validation.ps1` 가상 전송 검증 37/37 통과.
- 실행 프로세스의 실제 UI 컴포넌트 상태를 읽는 자동 검증으로, 서로 다른 물리 기기, 렌더링의 시각 품질, 실제 게임패드 입력 및 액티브 스킬 발동은 별도 테스트 대상이다.
- 당시 Fusion SDK 로그에 Cloud Datagram Encryption 비활성화 메시지가 남았다. 별도 네이티브 플러그인 적용 결과는 아래에 추가했다. [Photon 연결 암호화 문서](https://doc.photonengine.com/ko-kr/fusion/v2/manual/advanced/encryption)

### 재실행

개발 빌드는 프로젝트의 활성 씬을 그대로 포함한다. `-onlineLiveQa` 인수가 있을 때만 실행되는 테스트가 실제 방을 생성하며, 일반 게임 실행에는 영향을 주지 않는다.

```powershell
unity build <Unity-project> --target StandaloneWindows64 --execute-method YutArena.Online.OnlineLiveVerificationBuild.Build --output <build-path>/INDIEGO-QA.exe
& ./Assets/Scripts/OnlineService/Validation~/Run-LiveVerification.ps1 -Executable <build-path>/INDIEGO-QA.exe -Mode Escape
```

`-Mode`는 `Escape`, `Classic`, `KillTheKing` 중 하나를 지정한다. 각 실행은 결과 폴더에 `host.report`, `guest.report`, `kick.report`, 경기 종료 상태와 Unity 로그를 남긴다. 테스트 프로세스가 종료되면 임시 방 비밀번호 파일을 삭제한다.

## Photon Datagram Encryption (2026-12-22)

- Photon 공식 영문 다운로드 경로에서 `Photon-Realtime-PhotonDatagramEncryptorPlugin-6.0.4-LTS-984.7z`를 확보했다. SHA-256 `1E2E7D16C149DD2303E45DE727067B98BD58681F5155C5D1D9AFB4C27DA007D0`. [공식 다운로드](https://downloads.photonengine.com/en-us/download/realtime-core/photon-realtime-photondatagramencryptorplugin-6.0.4-lts-984.7z)
- Windows용 Release DLL(x86/x64), Realtime 5 호환 래퍼, Unity 임포트 설정과 라이선스·제3자 고지를 `ThirdParty/Photon/PhotonLibs/PhotonDatagramEncryptorPlugin/`에 추가했다. 현재 암호화 적용 및 실서버 검증 대상은 Windows 플레이어이고, 다른 플랫폼용 바이너리는 별도 적용이 필요하다.
- `PhotonFusionTransport.AppSettings()`에서 Windows x86/x64 연결의 복사 설정을 UDP, AuthOnceWss, 포트 443, DatagramEncryptionGCM으로 맞추고, UDP 이외 프로토콜로의 자동 전환을 비활성화한다. 네이티브 버전 함수 호출로 DLL 로드를 확인한다. 기존 프로젝트 전역 AppSettings는 유지한다.
- Fusion 2.1.4(Build 2500)에서 GCM 연결 성공 후 직접 연결된 게스트를 추방하면 `Fusion.Encryption.DataEncryptor.VerifyHash`의 `ArgumentOutOfRangeException`으로 방장이 종료되는 현상을 재현했다. GCM 세션은 `DisableNATPunchthrough = true`로 Photon Relay를 사용하도록 적용했다. 기존 Fusion EncryptionConfig도 활성화 상태로 유지한다.
- 실서버 검증에서 SDK의 실제 `DatagramEncryptedConnection` 플래그, GCM 모드, UDP, 네이티브 구현 타입, 플러그인 버전 및 Relay 연결 유형을 참가자별로 확인한다. 인증·준비·추방·게스트 교체·경기·개인 HUD·종료 결과·대기실 복귀를 같은 자동화 시나리오에서 검사한다.

| 실제 Photon Cloud 한국 리전 | 최종 경기 결과 | 방장/게스트 윷 요청 | GCM/추방/동기화 |
| --- | --- | --- | --- |
| 클래식 | 46턴, TeamA 말 4개 완주 | 31 / 29 | 통과 |
| 이스케이프 | 17턴, TeamA 탈출 점수 4 | 12 / 8 | 통과 |
| 킬 더 킹 | 10라운드, TeamB 승리(HP 0:3) | 14 / 14 | 통과 |

최종 Windows x64 개발 빌드에서 3개 방의 독립 클라이언트 9개 모두 GCM과 네이티브 버전 `0x06000400`을 확인했다. 세 경기의 양쪽 종료 상태 파일은 완전히 일치했다. 모든 추방과 교체 참가자 입장 및 대기실 복귀가 완료됐으며, 기존 Cloud Encryption 비활성화 로그와 직접 연결 추방 예외는 최종 실행에 발생하지 않았다. `Run-Validation.ps1` 37/37 통과.

2027-01-02: 알약이 Windows x86 네이티브 DLL을 `Gen:Variant.Babar.767085`로 탐지해 접근을 차단했다. 공식 원본과의 바이너리 대조 및 오탐 확인이 완료될 때까지 x86 DLL을 배포 대상에서 제외한다. Windows x64의 GCM 네이티브 구현과 연결 설정은 유지하며, x86에서 온라인 연결을 요청하면 64비트 빌드가 필요하다는 오류를 반환한다.

## 액티브 스킬 실서버 검증

- 방장과 게스트가 이스케이프에서 윤누리(모 아니면 도)와 유가람(한번 더)을 선택한다. 두 번째 실행은 캐릭터를 서로 교환한다. 스킬 사용에 필요한 SP는 정상 턴 진행으로 획득하고 기존 활성 스킬 버튼을 눌러 사용한다.
- 발동 전후 동일한 턴에서 양쪽 클라이언트의 SP, 상대 SP, 쿨다운, 스킬 효과와 추가 던지기 상태를 대조한다. 소모 이벤트(`ActiveSkillSpend`) 한 번, 사용자 자신의 성공 알림 한 번, 자기 HUD의 SP 표시를 검사한다.
- 윤누리의 다음 윷은 도 또는 모만 나와야 하고 효과가 소멸해야 한다. 유가람은 이동 대기 단계에서 즉시 스킬 추가 던지기 1회를 얻어 던지기 단계로 전환하며 실제 추가 윷 던지기로 사용해야 한다. 양쪽에서 확인한 윷 결과와 상태를 비교한다.
- 기존 게스트 상태 적용 경로는 SP 감소 알림을 `SkillEffectGain`으로 분류했다. `CharacterSkillRegistry.ApplyOnlineResources`에서 음수 변화는 `ActiveSkillSpend`로 전달하도록 수정했다.

Photon Cloud 한국 리전과 Windows x64 개발 빌드에서 확인한 결과다. 총 네 번의 발동에서 두 클라이언트가 시전자 SP 3→0, `ActiveSkillSpend` 이벤트 1회, 쿨다운 3턴, 상대 SP 유지에 일치했다.

| 방장 스킬 | 게스트 스킬 | 양쪽 결과 |
| --- | --- | --- |
| 윤누리 | 유가람 | 윤누리의 다음 윷은 모, 유가람은 추가 던지기 1회 사용 |
| 유가람 | 윤누리 | 유가람은 추가 던지기 1회 사용, 윤누리의 다음 윷은 도 |

역할 교환 테스트 첫 시도는 추방 직후 교체 게스트 입장 단계에서 Photon의 `GameIsFull` 응답을 받았다. 새 비공개 방에서 역할 교환과 스킬 검증을 다시 실행했다.

```powershell
& ./Assets/Scripts/OnlineService/Validation~/Run-LiveVerification.ps1 -Executable <build-path>/INDIEGO-QA.exe -Mode Escape -ActiveSkills
& ./Assets/Scripts/OnlineService/Validation~/Run-LiveVerification.ps1 -Executable <build-path>/INDIEGO-QA.exe -Mode Escape -ActiveSkills -SwapSkills
```
