using System.Collections.Generic;
using UnityEngine;
using YutArena.Common;
using YutArena.InGame;

/// <summary>
/// Resolves piece movement, stacking, and captures. Positive move counts move
/// forward; negative values are back-do moves.
/// </summary>
public sealed class PieceMovementManager : MonoBehaviour
{
    [SerializeField] private PlayerManager playerManager;
    private MapManager mapManager;

    internal event System.Action<BoardMovePresentation> OnVisualMoveResolved;

    /// <summary>
    /// Read-only geometric distance: stop at junctions to take shortcuts, then pass the shared start to finish.
    /// Separate from Escape's fixed distance score. Does not simulate CC, skills, captures, or throws.
    /// </summary>
    internal static bool TryCountMinimumGoalSteps(BoardTileId current, BoardTileId previous, out int remaining)
    {
        remaining = -1;
        // The longest normal route is shorter than this bound; corrupt data must not loop in the QA poll.
        for (int steps = 1; steps <= 32; steps++)
        {
            if (current == BoardTileId.None) { remaining = steps; return true; }
            if (current < BoardTileId.Outer01 || current > BoardTileId.Inner08 || current == BoardTileId.Corner04)
                return false;
            // On this board, stopping at each junction permits the shortest forward shortcut.
            BoardTileId next = GetNextForwardTile(current, previous, true, true);
            previous = current;
            current = next;
        }
        return false;
    }

    /// <summary>
    /// 현재 보드 위에 있는 지정 말의 골인까지 남은 칸 수를 반환합니다.
    /// Escape 제한시간 동점 판정에서 사용합니다.
    /// PieceId는 플레이어별로 다시 0부터 시작하므로 playerId와 함께 전달해야 합니다.
    /// </summary>
    public bool TryGetRemainingStepsToGoal(int playerId, int pieceId, out int remainingSteps)
    {
        remainingSteps = -1;

        if (playerManager == null ||
            !playerManager.TryGetPlayer(playerId, out PlayerController player) ||
            !player.TryGetPieceData(pieceId, out PlayerRuntimeData.PieceRuntimeData piece) ||
            piece.State != PieceState.InBoard)
        {
            return false;
        }

        // Escape의 거리는 실제 이동 경로 길이가 아니라 기획에서 정의한 각 칸의 고정 점수입니다.
        // 호출자는 말 ID만 전달하고, 현재 타일 조회와 값 매핑은 여기서 처리합니다.
        switch (piece.CurrentTileId)
        {
            case BoardTileId.None:
            case BoardTileId.Start:
            case BoardTileId.Goal:
                remainingSteps = 0;
                return true;

            case BoardTileId.Outer01: remainingSteps = 10; return true;
            case BoardTileId.Outer02: remainingSteps = 9; return true;
            case BoardTileId.Outer03: remainingSteps = 8; return true;
            case BoardTileId.Outer04: remainingSteps = 7; return true;
            case BoardTileId.Corner01: remainingSteps = 6; return true;

            case BoardTileId.Outer05: remainingSteps = 10; return true;
            case BoardTileId.Outer06: remainingSteps = 9; return true;
            case BoardTileId.Outer07: remainingSteps = 8; return true;
            case BoardTileId.Outer08: remainingSteps = 7; return true;
            case BoardTileId.Corner02: remainingSteps = 6; return true;

            case BoardTileId.Outer09: remainingSteps = 9; return true;
            case BoardTileId.Outer10: remainingSteps = 8; return true;
            case BoardTileId.Outer11: remainingSteps = 7; return true;
            case BoardTileId.Outer12: remainingSteps = 6; return true;
            case BoardTileId.Corner03: remainingSteps = 5; return true;

            case BoardTileId.Outer13: remainingSteps = 4; return true;
            case BoardTileId.Outer14: remainingSteps = 3; return true;
            case BoardTileId.Outer15: remainingSteps = 2; return true;
            case BoardTileId.Outer16: remainingSteps = 1; return true;

            case BoardTileId.Center: remainingSteps = 3; return true;
            case BoardTileId.Inner01: remainingSteps = 5; return true;
            case BoardTileId.Inner02: remainingSteps = 4; return true;
            case BoardTileId.Inner03: remainingSteps = 7; return true;
            case BoardTileId.Inner04: remainingSteps = 6; return true;
            case BoardTileId.Inner05: remainingSteps = 5; return true;
            case BoardTileId.Inner06: remainingSteps = 4; return true;
            case BoardTileId.Inner07: remainingSteps = 2; return true;
            case BoardTileId.Inner08: remainingSteps = 1; return true;
        }

        return false;
    }

    /// <summary>
    /// 하이라이트 UI 전용: 지정 말이 moveCount 만큼 이동하면 도착하게 될 타일을 계산합니다.
    /// 실제 이동/잡기/업기/완주/스킬 처리는 전혀 하지 않으며(부작용 0), PieceRuntimeData 도
    /// 건드리지 않습니다. 전이 규칙은 TryMovePiece 의 걷기 루프와 동일한 함수를 공유합니다.
    ///
    /// 주의: CharacterSkillRegistry.ModifyMoveCount(전우치 2배 등)는 부작용이 있어 여기서
    /// 호출하지 않습니다. 이동량 보정 스킬이 걸린 경우 실제 도착지와 다를 수 있습니다.
    /// </summary>
    /// <param name="landingTile">도착 타일. reachesFinish 가 true 면 BoardTileId.None(판 밖).</param>
    /// <param name="reachesFinish">이번 이동으로 참먹이를 지나 완주하게 되는지 여부.</param>
    /// <returns>이동할 수 있는 목적지가 있으면 true. (예: 대기 중인 말 + 뒷도 → false)</returns>
    public bool TryPreviewLanding(
        int playerId,
        int pieceId,
        int moveCount,
        out BoardTileId landingTile,
        out bool reachesFinish)
    {
        landingTile = BoardTileId.None;
        reachesFinish = false;

        if (moveCount == 0)
            return false;

        if (playerManager == null ||
            !playerManager.TryGetPlayer(playerId, out PlayerController player) ||
            !player.TryGetPieceData(pieceId, out PlayerRuntimeData.PieceRuntimeData piece) ||
            piece.State == PieceState.Goal)
        {
            return false;
        }

        // 실제 말 대신 raw 타일 값만 들고 한 칸씩 시뮬레이션 (MoveTo 미러).
        BoardTileId curr = piece.CurrentTileId;
        BoardTileId prev = piece.PreviousTileId;
        bool inBoard = piece.State == PieceState.InBoard;
        bool isBackward = moveCount < 0;
        int steps = Mathf.Abs(moveCount);

        for (int step = 0; step < steps; step++)
        {
            // 참먹이를 지나쳐 완주하는 경우 (TryMovePiece 의 완주 판정과 동일).
            if (!isBackward && inBoard && curr == BoardTileId.None)
            {
                landingTile = BoardTileId.None;
                reachesFinish = true;
                return true;
            }

            BoardTileId next = isBackward
                ? GetNextBackwardTile(curr, prev, true)
                : GetNextForwardTile(curr, prev, step == 0, true);

            prev = curr;
            curr = next;
            if (next != BoardTileId.None)
                inBoard = true;
        }

        // 대기 중인 말이 뒤로 갈 곳이 없는 경우 등: 목적지 없음.
        if (curr == BoardTileId.None && !inBoard)
            return false;

        landingTile = curr;
        // 버그 수정: 예전엔 참먹이에 "딱 멈추는" 경우도 완주로 알려줘서 네비게이팅에 탈출 표시가 떴음.
        // 실제 이동(TryMovePiece)은 참먹이에 멈추면 판에 남고 지나가야 완주 → 미리보기도 똑같이 맞춤.
        // (지나가서 완주하는 경우는 위 반복문 안에서 이미 reachesFinish = true 로 돌려줌)
        reachesFinish = false;
        return true;
    }

    //수정: 일반 이동과 캐릭터 스킬 이동을 구분할 수 있도록 선택 인자를 추가했습니다.
    public bool TryMovePiece(
        int playerId,
        int pieceId,
        int moveCount,
        bool isSkillMove = false)
    {
        if (playerManager == null)
        {
            Debug.LogError("PieceMovementManager requires a PlayerManager reference.", this);
            return false;
        }

        if (moveCount == 0)
        {
            //나중에 낙 처리(movecount를 0으로 주면 낙으로 처리 예정)
            Debug.LogWarning("Move count cannot be zero.", this);
            return false;
        }

        if (!playerManager.TryGetPlayer(playerId, out PlayerController player) ||
            !player.TryGetPieceData(pieceId, out PlayerRuntimeData.PieceRuntimeData selectedPiece))
        {
            Debug.LogError($"Could not find Player {playerId}, Piece {pieceId + 1}.", this);
            return false;
        }

        //수정: UI 이외의 호출도 공통 CC 이동 제한을 적용합니다.
        if (!CcEffectService.CanMove(selectedPiece)) return false;

        //수정: 실제 이동 전에 Player 스킬 시스템에서 최종 이동량을 결정합니다.
        bool isFirstBoardMove = selectedPiece.State == PieceState.Waiting;
        int captureMoveCount = moveCount;
        moveCount = CharacterSkillRegistry.ModifyMoveCount(
            new CharacterMoveRequest(
                playerId,
                pieceId,
                moveCount,
                isFirstBoardMove,
                isSkillMove));
        if (moveCount == 0)
        {
            Debug.LogWarning("A character skill changed the move count to zero.", this);
            return false;
        }

        List<PlayerRuntimeData.PieceRuntimeData> movingPieces = GetMovingPieces(player, selectedPiece);
        BoardTileId startingTile = selectedPiece.CurrentTileId;
        var beforeMove = CaptureVisualBoard();
        //수정: 경로 기반 패시브에 전달할 실제 이동 타일을 기록합니다.
        var path = new List<BoardTileId>();
        bool isBackward = moveCount < 0;
        int stepCount = Mathf.Abs(moveCount);

        for (int step = 0; step < stepCount; step++)
        {
            // A piece that has stopped on the shared start tile goals only when
            // it attempts to move past that tile.
            if (!isBackward && selectedPiece.State == PieceState.InBoard &&
                selectedPiece.CurrentTileId == BoardTileId.None)
            {
                SetGroupGoal(movingPieces);
                //수정: 완주로 보드를 벗어난 마지막 경로도 기록합니다.
                path.Add(BoardTileId.None);
                break;
            }

            BoardTileId nextTile = isBackward
                ? GetNextBackwardTile(selectedPiece)
                : GetNextForwardTile(selectedPiece, step == 0);

            foreach (PlayerRuntimeData.PieceRuntimeData movingPiece in movingPieces)
                movingPiece.MoveTo(nextTile);

            //수정: 한 칸씩 이동한 전체 경로를 Player 스킬 시스템에 전달하기 위해 저장합니다.
            path.Add(nextTile);
        }

        //수정: 대기 상태의 말이 처음 보드에 진입한 시점을 알립니다.
        if (isFirstBoardMove && selectedPiece.State == PieceState.InBoard)
            CharacterSkillRegistry.NotifyPieceEnteredBoard(playerId, pieceId);

        // Goal pieces have been removed from the board and cannot interact.
        if (selectedPiece.State == PieceState.Goal)
        {
            PublishVisualMove(selectedPiece, startingTile, path, beforeMove);
            //수정: 완주한 이동도 이동 완료 이벤트에서 누락되지 않도록 전달합니다.
            NotifyMoveCompleted(playerId, movingPieces, startingTile, path);
            QaDebugLog.Event($"[완주] {QaDebugLog.Piece(playerId, pieceId)} | 실제 말 수={movingPieces.Count}", this);
            return true;
        }

        //수정: 잡기 패시브 판단에 공격 말 ID와 업힌 실제 말 수를 함께 전달합니다.
        ResolveCaptures(
            playerId,
            selectedPiece.PieceId,
            movingPieces.Count,
            selectedPiece.CurrentTileId,
            UsesTeamStacking(CurrentSettings) ? captureMoveCount : moveCount);
        ResolveStacking(player, movingPieces, selectedPiece.CurrentTileId);
        BoardTileId landingTile = selectedPiece.CurrentTileId;
        PublishVisualMove(selectedPiece, startingTile, path, beforeMove);
        //수정: 잡기와 업기 처리가 끝난 뒤 최종 이동 결과를 Player 시스템에 알립니다.
        NotifyMoveCompleted(playerId, movingPieces, startingTile, path);

        if (mapManager == null)
            mapManager = FindFirstObjectByType<MapManager>();
        // 이동 완료 패시브가 말을 다른 칸으로 옮겼다면 그 이동에서 도착 효과를 처리합니다.
        if (mapManager != null && selectedPiece.CurrentTileId == landingTile)
            mapManager.ResolveSpecialTile(player, selectedPiece, movingPieces.Count, this);

        return true;
    }

    internal BoardPiecePose[] CaptureVisualBoard() =>
        OnVisualMoveResolved != null ? BoardPiecePose.Capture(playerManager) : null;

    internal void PublishVisualMove(PlayerRuntimeData.PieceRuntimeData mover, BoardTileId start,
        IReadOnlyList<BoardTileId> path, BoardPiecePose[] before)
    {
        if (OnVisualMoveResolved == null || before == null || path.Count == 0) return;
        OnVisualMoveResolved.Invoke(new BoardMovePresentation
        {
            player = mover.OwnerPlayerId, pieces = new[] { mover.PieceId },
            path = new List<BoardTileId>(path).ToArray(), start = start, before = before,
            landed = BoardPiecePose.Capture(playerManager), hasPoses = true, finished = mover.State == PieceState.Goal
        });
    }

    //수정: 이동한 모든 말에 출발지, 도착지, 전체 경로를 전달하는 공통 알림입니다.
    private static void NotifyMoveCompleted(
        int playerId,
        IReadOnlyList<PlayerRuntimeData.PieceRuntimeData> movingPieces,
        BoardTileId startingTile,
        IReadOnlyList<BoardTileId> path)
    {
        foreach (PlayerRuntimeData.PieceRuntimeData piece in movingPieces)
        {
            CharacterSkillRegistry.NotifyMoveCompleted(
                new CharacterMoveRecord(
                    piece.OwnerPlayerId,
                    piece.PieceId,
                    startingTile,
                    piece.CurrentTileId,
                    path));
        }
    }

    private static List<PlayerRuntimeData.PieceRuntimeData> GetMovingPieces(
        PlayerController player,
        PlayerRuntimeData.PieceRuntimeData selectedPiece)
    {
        return selectedPiece.GetStackMembers();
    }

    internal static GameStartSettings CurrentSettings =>
        UnityEngine.Object.FindFirstObjectByType<YutArena.Managers.TestTurnManager>()?.Settings ??
        GameStartSettingsHolder.Current;

    internal static bool UsesTeamStacking(GameStartSettings settings) => settings != null &&
        settings.isTeamMode && (settings.teamMode == TeamMode.TeamMode1 || settings.teamMode == TeamMode.TeamMode2);

    private static bool AreFriendly(GameStartSettings settings, int first, int second) =>
        first == second || (UsesTeamStacking(settings) &&
            MatchCompositionRule.GetTeamSlot(settings, (PlayerSlot)first) != TeamSlot.None &&
            MatchCompositionRule.GetTeamSlot(settings, (PlayerSlot)first) ==
            MatchCompositionRule.GetTeamSlot(settings, (PlayerSlot)second));

    private static void SetGroupGoal(List<PlayerRuntimeData.PieceRuntimeData> movingPieces)
    {
        foreach (PlayerRuntimeData.PieceRuntimeData piece in movingPieces)
            piece.SetGoal();
    }

    //수정: 캐릭터 잡기 패시브가 판단할 수 있도록 공격 말 정보를 추가로 받습니다.
    private void ResolveCaptures(
        int movingPlayerId,
        int movingPieceId,
        int movingPieceCount,
        BoardTileId landingTile,
        int moveCount)
    {
        GameStartSettings settings = CurrentSettings;
        if (UsesTeamStacking(settings))
        {
            ResolveTeamCaptures(settings, movingPlayerId, movingPieceId, movingPieceCount, landingTile, moveCount);
            return;
        }
        playerManager.TryGetPlayer(movingPlayerId, out var captor);
        captor.TryGetPieceData(movingPieceId, out var captorPiece);
        foreach (PlayerController otherPlayer in playerManager.ActivePlayers)
        {
            if (otherPlayer.PlayerId == movingPlayerId)
                continue;

            //수정: 공격 말 수만큼만 퇴장시키는 스킬 결과를 계산합니다.
            int limitedRetiredCount = 0;
            // 먼저 잡힌 선두가 스택을 정리해도 업힌 말의 원래 역할을 유지합니다.
            var wasStackLeader = new Dictionary<int, bool>();
            foreach (PlayerRuntimeData.PieceRuntimeData candidate in otherPlayer.RuntimeData.Pieces)
                if (candidate.State == PieceState.InBoard && candidate.CurrentTileId == landingTile)
                    wasStackLeader[candidate.PieceId] =
                        !candidate.IsStacked ||
                        candidate.PieceId == candidate.StackLeaderPieceId;
            foreach (PlayerRuntimeData.PieceRuntimeData targetPiece in otherPlayer.RuntimeData.Pieces)
            {
                if (targetPiece.State != PieceState.InBoard || targetPiece.CurrentTileId != landingTile)
                    continue;

                //수정: 실제 잡기 전에 Player 스킬 시스템에 잡기 판단을 요청합니다.
                bool wouldGrantExtraThrow = GrantsCaptureExtraThrow(moveCount);
                var request = new CharacterCaptureRequest(
                    movingPlayerId,
                    movingPieceId,
                    otherPlayer.PlayerId,
                    targetPiece.PieceId,
                    movingPieceCount,
                    wouldGrantExtraThrow);
                CharacterCaptureDecision decision =
                    CharacterSkillRegistry.EvaluateIncomingCapture(request);
                string qaTargets = QaDebugLog.Stack(otherPlayer.PlayerId, targetPiece);

                //수정: 방어, 분신 소모, 부품 전환 결과면 기본 잡기를 실행하지 않습니다.
                if (decision == CharacterCaptureDecision.Prevent ||
                    decision == CharacterCaptureDecision.ConsumeCloneWithoutBonus ||
                    decision == CharacterCaptureDecision.ConvertToParts)
                {
                    if (wasStackLeader[targetPiece.PieceId])
                        QaDebugLog.Capture(request, decision, qaTargets, false);
                    continue;
                }

                //수정: 캐릭터 판단에 따라 기본 잡기 또는 제한 퇴장을 적용합니다.
                CcDefine captureCc;
                if (decision == CharacterCaptureDecision.LimitRetireToAttackingCount)
                {
                    if (limitedRetiredCount >= movingPieceCount)
                        continue;

                    limitedRetiredCount++;
                    captureCc = CcDefine.Retire;
                }
                else
                {
                    captureCc = GetCaptureCc(wasStackLeader[targetPiece.PieceId], moveCount);
                }

                //수정: 표식 보상 및 CC 적용은 Character 효과 처리기에 위임합니다.
                CcEffectService.RewardMarks(targetPiece, request);
                targetPiece.SetCaptured(captureCc, captorPiece);
                QaDebugLog.Capture(request, decision, qaTargets, targetPiece.State == PieceState.Waiting);
                //수정: 실제 잡기 이후 방어자 퇴장과 공격자 잡기 완료를 알립니다.
                CharacterSkillRegistry.NotifyCaptureCompleted(request);
            }
        }
    }

    private void ResolveTeamCaptures(GameStartSettings settings, int attackerId, int attackingPieceId,
        int attackingCount, BoardTileId tile, int moveCount)
    {
        var targets = new HashSet<PlayerRuntimeData.PieceRuntimeData>();
        foreach (var owner in playerManager.ActivePlayers)
        {
            // 아군은 방어/분신 판정에 진입시키지 않고 업기 단계에서만 처리합니다.
            if (AreFriendly(settings, attackerId, owner.PlayerId)) continue;
            foreach (var piece in owner.RuntimeData.Pieces)
                if (piece.State == PieceState.InBoard && piece.CurrentTileId == tile)
                    targets.Add(CcEffectService.StackLeader(piece));
        }

        foreach (var leader in targets)
        {
            if (leader.State != PieceState.InBoard || leader.CurrentTileId != tile) continue;
            var request = new CharacterCaptureRequest(attackerId, attackingPieceId, leader.OwnerPlayerId,
                leader.PieceId, attackingCount, GrantsCaptureExtraThrow(moveCount));
            var decision = CharacterSkillRegistry.EvaluateIncomingCapture(request);
            string qaTargets = QaDebugLog.Stack(leader.OwnerPlayerId, leader);
            if (decision == CharacterCaptureDecision.Prevent ||
                decision == CharacterCaptureDecision.ConsumeCloneWithoutBonus ||
                decision == CharacterCaptureDecision.ConvertToParts)
            {
                QaDebugLog.Capture(request, decision, qaTargets, false);
                continue;
            }

            CcEffectService.RewardMarks(leader, request);
            playerManager.TryGetPlayer(attackerId, out var captor);
            captor.TryGetPieceData(attackingPieceId, out var captorPiece);
            leader.SetCaptured(decision == CharacterCaptureDecision.LimitRetireToAttackingCount
                ? CcDefine.Retire : GetCaptureCc(true, moveCount), captorPiece);
            QaDebugLog.Capture(request, decision, qaTargets, leader.State == PieceState.Waiting);
            CharacterSkillRegistry.NotifyCaptureCompleted(request);
        }
    }

    //수정: 잡기 추가 던지기 판정을 요청 정보와 실제 잡기 처리에서 함께 사용합니다.
    private static bool GrantsCaptureExtraThrow(int moveCount)
    {
        return moveCount == -1 || (moveCount >= 1 && moveCount <= 3);
    }

    private static CcDefine GetCaptureCc(bool wasStackLeader, int moveCount)
    {
        //수정: 중복된 추가 던지기 조건을 공통 함수로 통일했습니다.
        bool grantsExtraThrow = GrantsCaptureExtraThrow(moveCount);

        // A stacked group grants only one extra throw: its carrier is Kill,
        // and all carried pieces are Retire.
        if (grantsExtraThrow && wasStackLeader)
        {
            return CcDefine.Kill;
        }

        return CcDefine.Retire;
    }

    private void ResolveStacking(
        PlayerController player,
        List<PlayerRuntimeData.PieceRuntimeData> movingPieces,
        BoardTileId landingTile)
    {
        ResolveFriendlyStack(playerManager, player, movingPieces, landingTile);
    }

    internal static void ResolveFriendlyStack(PlayerManager players, PlayerController player,
        IReadOnlyList<PlayerRuntimeData.PieceRuntimeData> movingPieces, BoardTileId landingTile)
    {
        var piecesOnTile = new List<PlayerRuntimeData.PieceRuntimeData>();
        PlayerRuntimeData.PieceRuntimeData stationaryPiece = null;
        GameStartSettings settings = CurrentSettings;
        IReadOnlyList<PlayerController> owners = players != null
            ? players.ActivePlayers : new[] { player };
        foreach (var owner in owners)
        {
            if (!AreFriendly(settings, player.PlayerId, owner.PlayerId)) continue;
            foreach (PlayerRuntimeData.PieceRuntimeData piece in owner.RuntimeData.Pieces)
            {
                if (piece.State != PieceState.InBoard || piece.CurrentTileId != landingTile ||
                    piece.Cc.Has(CcDefine.Parts))
                    continue;

                piecesOnTile.Add(piece);

                bool arriving = false;
                for (int i = 0; i < movingPieces.Count; i++)
                    if (ReferenceEquals(movingPieces[i], piece)) { arriving = true; break; }
                if (stationaryPiece == null && !arriving)
                    stationaryPiece = piece;
            }
        }

        // No friendly piece was already on the tile, so an existing stack
        // remains unchanged and a lone piece stays unstacked.
        if (stationaryPiece == null)
            return;

        var leader = CcEffectService.StackLeader(stationaryPiece);
        if (players == null || !players.TryGetPlayer(leader.OwnerPlayerId, out var leaderOwner))
            leaderOwner = player;
        int stackGroupId = leader.IsStacked ? leader.StackGroupId : leaderOwner.RuntimeData.CreateStackGroupId();

        foreach (PlayerRuntimeData.PieceRuntimeData piece in piecesOnTile)
            piece.SetStackGroup(stackGroupId, leader);
    }

    private static BoardTileId GetNextForwardTile(
        PlayerRuntimeData.PieceRuntimeData piece,
        bool isStartingThisMove)
    {
        //수정: 실제 이동은 종전과 동일. raw 타일 값만 받는 오버로드로 위임합니다.
        return GetNextForwardTile(piece.CurrentTileId, piece.PreviousTileId, isStartingThisMove, false);
    }

    //수정: TryPreviewLanding(하이라이트용)이 말 객체 없이 경로를 계산할 수 있도록
    //현재/이전 타일 값만 받는 오버로드를 추가했습니다. 전이 규칙은 종전과 100% 동일하며,
    //silent=true면 미정의 타일 로그를 생략합니다(미리보기가 매 프레임 재계산되므로).
    private static BoardTileId GetNextForwardTile(
        BoardTileId current,
        BoardTileId previous,
        bool isStartingThisMove,
        bool silent)
    {
        if (current == BoardTileId.None)
            return BoardTileId.Outer01;

        if (isStartingThisMove && current == BoardTileId.Corner01)
            return BoardTileId.Inner01;
        if (isStartingThisMove && current == BoardTileId.Corner02)
            return BoardTileId.Inner05;
        if (isStartingThisMove && current == BoardTileId.Center)
            return BoardTileId.Inner07;

        switch (current)
        {
            case BoardTileId.Outer01: return BoardTileId.Outer02;
            case BoardTileId.Outer02: return BoardTileId.Outer03;
            case BoardTileId.Outer03: return BoardTileId.Outer04;
            case BoardTileId.Outer04: return BoardTileId.Corner01;
            case BoardTileId.Corner01: return BoardTileId.Outer05;
            case BoardTileId.Outer05: return BoardTileId.Outer06;
            case BoardTileId.Outer06: return BoardTileId.Outer07;
            case BoardTileId.Outer07: return BoardTileId.Outer08;
            case BoardTileId.Outer08: return BoardTileId.Corner02;
            case BoardTileId.Corner02: return BoardTileId.Outer09;
            case BoardTileId.Outer09: return BoardTileId.Outer10;
            case BoardTileId.Outer10: return BoardTileId.Outer11;
            case BoardTileId.Outer11: return BoardTileId.Outer12;
            case BoardTileId.Outer12: return BoardTileId.Corner03;
            case BoardTileId.Corner03: return BoardTileId.Outer13;
            case BoardTileId.Outer13: return BoardTileId.Outer14;
            case BoardTileId.Outer14: return BoardTileId.Outer15;
            case BoardTileId.Outer15: return BoardTileId.Outer16;
            case BoardTileId.Outer16: return BoardTileId.None;
            case BoardTileId.Inner01: return BoardTileId.Inner02;
            case BoardTileId.Inner02: return BoardTileId.Center;
            case BoardTileId.Inner03: return BoardTileId.Inner04;
            case BoardTileId.Inner04: return BoardTileId.Corner03;
            case BoardTileId.Inner05: return BoardTileId.Inner06;
            case BoardTileId.Inner06: return BoardTileId.Center;
            case BoardTileId.Inner07: return BoardTileId.Inner08;
            case BoardTileId.Inner08: return BoardTileId.None;
            case BoardTileId.Center:
                return previous == BoardTileId.Inner02
                    ? BoardTileId.Inner03
                    : BoardTileId.Inner07;
            default:
                if (!silent)
                    Debug.LogError($"Undefined forward tile: {current}");
                return BoardTileId.None;
        }
    }

    private static BoardTileId GetNextBackwardTile(PlayerRuntimeData.PieceRuntimeData piece)
    {
        //수정: 실제 이동은 종전과 동일. raw 타일 값만 받는 오버로드로 위임합니다.
        return GetNextBackwardTile(piece.CurrentTileId, piece.PreviousTileId, false);
    }

    //수정: TryPreviewLanding(하이라이트용) 전용 오버로드. 후진 규칙은 종전과 100% 동일합니다.
    private static BoardTileId GetNextBackwardTile(
        BoardTileId current,
        BoardTileId previous,
        bool silent)
    {
        switch (current)
        {
            case BoardTileId.None:
                if (previous == BoardTileId.Outer01)
                    return BoardTileId.Outer16;
                if (previous == BoardTileId.Inner08)
                    return BoardTileId.Inner08;
                if (previous == BoardTileId.Outer16)
                    return BoardTileId.Outer16;
                return BoardTileId.None;

            case BoardTileId.Outer01: return BoardTileId.None;
            case BoardTileId.Outer02: return BoardTileId.Outer01;
            case BoardTileId.Outer03: return BoardTileId.Outer02;
            case BoardTileId.Outer04: return BoardTileId.Outer03;
            case BoardTileId.Corner01: return BoardTileId.Outer04;
            case BoardTileId.Outer05: return BoardTileId.Corner01;
            case BoardTileId.Outer06: return BoardTileId.Outer05;
            case BoardTileId.Outer07: return BoardTileId.Outer06;
            case BoardTileId.Outer08: return BoardTileId.Outer07;
            case BoardTileId.Corner02: return BoardTileId.Outer08;
            case BoardTileId.Outer09: return BoardTileId.Corner02;
            case BoardTileId.Outer10: return BoardTileId.Outer09;
            case BoardTileId.Outer11: return BoardTileId.Outer10;
            case BoardTileId.Outer12: return BoardTileId.Outer11;
            case BoardTileId.Corner03:
                return previous == BoardTileId.Inner04
                    ? BoardTileId.Inner04
                    : BoardTileId.Outer12;
            case BoardTileId.Outer13: return BoardTileId.Corner03;
            case BoardTileId.Outer14: return BoardTileId.Outer13;
            case BoardTileId.Outer15: return BoardTileId.Outer14;
            case BoardTileId.Outer16: return BoardTileId.Outer15;
            case BoardTileId.Inner01: return BoardTileId.Corner01;
            case BoardTileId.Inner02: return BoardTileId.Inner01;
            case BoardTileId.Inner03: return BoardTileId.Center;
            case BoardTileId.Inner04: return BoardTileId.Inner03;
            case BoardTileId.Inner05: return BoardTileId.Corner02;
            case BoardTileId.Inner06: return BoardTileId.Inner05;
            case BoardTileId.Inner07: return BoardTileId.Center;
            case BoardTileId.Inner08: return BoardTileId.Inner07;
            case BoardTileId.Center:
                return previous == BoardTileId.Inner03 ||
                       previous == BoardTileId.Inner02
                    ? BoardTileId.Inner02
                    : BoardTileId.Inner06;
            default:
                if (!silent)
                    Debug.LogError($"Undefined back-do tile: {current}");
                return BoardTileId.None;
        }
    }
}
