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

**후:** 온라인 턴 강조는 조작자 슬롯으로 표시한다. 각 화면 자기 슬롯에만 기존 이름 텍스트에 ‘(나)’를 붙인다. 윷 버튼/대기 말/액티브 조작은 현재 조작자만 사용하고, 참가자의 이스케이프 점수는 방장 값으로 그린다.

```csharp
RefreshTurnHighlights(OnlineMatchSession.Current != null ? turnManager.CurrentPerson : player);
// GetEscapeScore에서
if (OnlineMatchSession.Current is OnlineMatchSession match && !match.IsHost)
    return match.Board?.EscapeScore(team) ?? 0;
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

- 온라인 지원 모드는 클래식과 이스케이프다. 킬 더 킹은 HP, 아이템과 맵 효과를 별도로 복제해야 하므로 시작을 막는다. 로컬 모드는 변경하지 않는다.
- 경기 중 참가자가 끊기면 타이틀로 복귀한다. 경기 중 재접속·방장 이전, 결과 후 같은 방 재대기는 구현하지 않았다.
- 통신 버전이 달라졌으므로 참가자 모두 같은 코드로 빌드해야 한다.
- Unity 6000.3.18f1 재컴파일: 오류·경고 0개. Unity의 JsonUtility로 말 상태/CC, 턴·알림·스킬 패킷 왕복 확인.
- 가상 전송 검증 31/31 통과(.NET 9, 프로젝트의 타깃 버전 옵션 사용). 실제 Photon 방에서의 2PC 플레이는 아직 검증하지 않았다.
