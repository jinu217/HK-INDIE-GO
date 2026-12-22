using System;
using System.Collections.Generic;
using YutArena.Common;
using YutArena.InGame;
using YutArena.Managers;

/// <summary>UI가 SP 변경 원인을 구분할 때 사용합니다.</summary>
public enum SkillPointChangeSource
{
    BaseTurnGain,
    SkillEffectGain,
    ActiveSkillSpend
}

/// <summary>한 번의 SP 변경 결과를 UI에 전달하는 값입니다.</summary>
public readonly struct SkillPointChange
{
    public SkillPointChange(
        int playerId,
        int previousPoints,
        int currentPoints,
        int maximumPoints,
        int delta,
        SkillPointChangeSource source)
    {
        PlayerId = playerId;
        PreviousPoints = previousPoints;
        CurrentPoints = currentPoints;
        MaximumPoints = maximumPoints;
        Delta = delta;
        Source = source;
    }

    public int PlayerId { get; }
    public int PreviousPoints { get; }
    public int CurrentPoints { get; }
    public int MaximumPoints { get; }
    public int Delta { get; }
    public SkillPointChangeSource Source { get; }
}

/// <summary>
/// 인게임 코드가 Character의 스킬 발동 조건과 CC 효과를 호출하는 공통 진입점입니다.
/// 캐릭터 프리팹 네 개가 등록되어도 플레이어/말 ID로 정확히 한 구현만 조회합니다.
/// </summary>
public static class CharacterSkillRegistry
{
    internal static readonly (YutResult result, float weight)[] DefaultYutProbabilityTable =
    {
        (YutResult.Do, 10.79f),
        (YutResult.Gae, 33.89f),
        (YutResult.Geol, 35.49f),
        (YutResult.Yut, 13.94f),
        (YutResult.Mo, 2.29f),
        (YutResult.BackDo, 3.59f),
        (YutResult.Nak, 0.01f)
    };

    private static readonly Dictionary<(int playerId, int pieceId), CharacterStatusBehaviour>
        Behaviours = new Dictionary<(int, int), CharacterStatusBehaviour>();
    private static readonly HashSet<TestYutRuleManager> BridgedYutManagers =
        new HashSet<TestYutRuleManager>();
    private static readonly HashSet<TestTurnManager> BridgedTurnManagers =
        new HashSet<TestTurnManager>();
    private static readonly Dictionary<(int playerId, CharacterData character), int>
        ActiveCooldowns = new Dictionary<(int, CharacterData), int>();
    private static readonly Dictionary<int, int> SkillPoints = new Dictionary<int, int>();
    private static TestTurnManager settingsOwner;

    /// <summary>
    /// Classic은 useSkill 값과 관계없이 캐릭터 스킬을 사용하지 않습니다.
    /// 말 등록/외형과 공용 CC는 유지하고 캐릭터 규칙만 이 조건을 따릅니다.
    /// </summary>
    public static bool AreSkillsEnabled
    {
        get
        {
            if (settingsOwner == null)
                settingsOwner = UnityEngine.Object.FindFirstObjectByType<TestTurnManager>();
            GameStartSettings settings = settingsOwner != null ? settingsOwner.Settings : null;
            settings = settings ?? GameStartSettingsHolder.Current;
            return settings != null && settings.gameMode != GameMode.Classic && settings.useSkill;
        }
    }

    /// <summary>
    /// SP가 변경됐을 때 UI나 별도 플레이어 시스템에 변경량을 전달합니다.
    /// </summary>
    public static event Action<int, int> SkillPointRequested;
    /// <summary>SP 획득·소비 후 현재값과 최대값을 UI에 전달합니다.</summary>
    public static event Action<SkillPointChange> SkillPointChanged;
    public static event Action<CharacterMoveRecord> MoveCompleted;

    [UnityEngine.RuntimeInitializeOnLoadMethod(
        UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetRuntimeState()
    {
        Behaviours.Clear();
        BridgedYutManagers.Clear();
        BridgedTurnManagers.Clear();
        ActiveCooldowns.Clear();
        SkillPoints.Clear();
        settingsOwner = null;
        CcEffectService.EndCaptureResolution();
        SkillPointRequested = null;
        SkillPointChanged = null;
        MoveCompleted = null;
    }

    internal static int Register(
        PlayerController owner,
        int requestedPieceId,
        CharacterStatusBehaviour behaviour)
    {
        if (owner == null) throw new ArgumentNullException(nameof(owner));
        if (behaviour == null) throw new ArgumentNullException(nameof(behaviour));
        if (!owner.IsInitialized || owner.PlayerId <= 0)
            throw new InvalidOperationException("PlayerController must be initialized before character registration.");

        int pieceId = requestedPieceId;
        if (pieceId < 0 || IsOccupiedByAnother(owner.PlayerId, pieceId, behaviour))
            pieceId = FindAvailablePieceId(owner);

        if (!owner.TryGetPieceData(pieceId, out _))
            throw new ArgumentOutOfRangeException(
                nameof(requestedPieceId),
                $"Player {owner.PlayerId} has no piece with ID {pieceId}.");

        Behaviours[(owner.PlayerId, pieceId)] = behaviour;
        CcEffectService.BindPieces(owner);
        return pieceId;
    }

    internal static void Unregister(CharacterStatusBehaviour behaviour)
    {
        if (behaviour == null) return;

        var keysToRemove = new List<(int playerId, int pieceId)>();
        foreach (KeyValuePair<(int playerId, int pieceId), CharacterStatusBehaviour> entry in Behaviours)
        {
            if (entry.Value == behaviour)
                keysToRemove.Add(entry.Key);
        }

        foreach ((int playerId, int pieceId) key in keysToRemove)
            Behaviours.Remove(key);
    }

    public static bool TryGet(
        int playerId,
        int pieceId,
        out CharacterStatusBehaviour behaviour)
    {
        return Behaviours.TryGetValue((playerId, pieceId), out behaviour) && behaviour != null;
    }

    public static int ModifyMoveCount(CharacterMoveRequest request)
    {
        CcEffectService.BeginCaptureResolution();
        if (!AreSkillsEnabled ||
            !TryGet(request.PlayerId, request.PieceId, out CharacterStatusBehaviour behaviour))
            return CcEffectService.ResolveMove(CcEffectService.GetPiece(request.PlayerId, request.PieceId), request);
        // Waiting 재투입 직전 초기화: 완주 후 외부 턴 매니저가 Waiting으로 바꾼 경우도 포함.
        // 첫 이동 예약을 세운 뒤 초기화하면 윤누리의 추가 이동이 지워지므로 반드시 먼저 처리합니다.
        if (request.IsFirstBoardMove) behaviour.PrepareForBoardReentry();
        return behaviour.ModifyMoveCount(request);
    }

    public static (YutResult, float)[] ModifyYutProbability(
        int playerId,
        (YutResult, float)[] currentTable)
    {
        if (!AreSkillsEnabled) return CcEffectService.ResolveProbability(playerId, currentTable);
        CharacterStatusBehaviour behaviour = FindFirstForPlayer(playerId);
        return behaviour != null
            ? behaviour.ModifyYutProbability(currentTable)
            : CcEffectService.ResolveProbability(playerId, currentTable);
    }

    public static bool ShouldGrantExtraThrow(
        int playerId,
        YutResult result,
        bool defaultValue)
    {
        if (!AreSkillsEnabled) return defaultValue;
        CharacterStatusBehaviour behaviour = FindFirstForPlayer(playerId);
        return behaviour != null
            ? behaviour.ShouldGrantExtraThrow(result, defaultValue)
            : defaultValue;
    }

    public static CharacterCaptureDecision EvaluateIncomingCapture(CharacterCaptureRequest request)
    {
        // 아군 접촉은 방어/분신 패시브를 소비하기 전에 차단합니다. Classic에도 적용됩니다.
        if (CharacterBoardUtility.AreAllies(request.AttackerPlayerId, request.TargetPlayerId))
        {
            CcEffectService.PrepareCapture(request, null, CharacterCaptureDecision.Prevent);
            return CharacterCaptureDecision.Prevent;
        }
        var piece = CcEffectService.GetPiece(request.TargetPlayerId, request.TargetPieceId);
        var leader = CcEffectService.StackLeader(piece);
        var effective = new CharacterCaptureRequest(request.AttackerPlayerId, request.AttackerPieceId,
            leader != null ? leader.OwnerPlayerId : request.TargetPlayerId,
            leader != null ? leader.PieceId : request.TargetPieceId,
            request.AttackingPieceCount, request.WouldGrantExtraThrow);
        if (!CcEffectService.TryGetCaptureDecision(effective, leader, out var decision))
        {
            decision = AreSkillsEnabled && TryGet(effective.TargetPlayerId, effective.TargetPieceId, out var target)
                ? target.EvaluateIncomingCapture(effective) : CcEffectService.ResolveCapture(leader, effective);
            CcEffectService.RememberCaptureDecision(effective, leader, decision);
        }
        CcEffectService.PrepareCapture(effective, piece, decision);
        return decision;
    }

    public static void NotifyPieceEnteredBoard(int playerId, int pieceId)
    {
        var piece = CcEffectService.GetPiece(playerId, pieceId);
        if (piece == CcEffectService.StackLeader(piece) &&
            AreSkillsEnabled && TryGet(playerId, pieceId, out CharacterStatusBehaviour behaviour))
            behaviour.OnPieceEnteredBoard();
    }

    public static void NotifyPieceRetired(int playerId, int pieceId)
    {
        if (AreSkillsEnabled && TryGet(playerId, pieceId, out CharacterStatusBehaviour behaviour))
            behaviour.OnPieceRetired();
    }

    public static void NotifyMoveCompleted(CharacterMoveRecord record)
    {
        CcEffectService.EndCaptureResolution();
        var moved = CcEffectService.GetPiece(record.PlayerId, record.PieceId);
        if (moved == CcEffectService.StackLeader(moved) &&
            AreSkillsEnabled && TryGet(record.PlayerId, record.PieceId, out CharacterStatusBehaviour behaviour))
        {
            behaviour.OnMoveCompleted(record);
            if (CcEffectService.GetPiece(record.PlayerId, record.PieceId)?.State == PieceState.Goal)
                behaviour.PrepareForBoardReentry();
        }

        if (AreSkillsEnabled)
            foreach (CharacterStatusBehaviour candidate in SnapshotBehaviours())
                if (IsStackLeader(candidate)) candidate.OnAnyPieceMoveCompleted(record);

        CcEffectService.OnMoveCompleted(record);
        MoveCompleted?.Invoke(record);
    }

    public static void NotifyCaptureCompleted(CharacterCaptureRequest request)
    {
        if (!AreSkillsEnabled) return;
        PlayerRuntimeData.PieceRuntimeData targetPiece =
            CcEffectService.GetPiece(request.TargetPlayerId, request.TargetPieceId);
        if (targetPiece == null || targetPiece.State != PieceState.Waiting)
            return;
        if (TryGet(request.AttackerPlayerId, request.AttackerPieceId, out CharacterStatusBehaviour attacker))
            attacker.OnCaptureCompleted(request);
    }

    public static void NotifyOwnerTurnStarted(int playerId)
    {
        if (!AreSkillsEnabled) return;
        TickActiveCooldowns(playerId);
        GrantBaseTurnSkillPoint(playerId);

        foreach (CharacterStatusBehaviour behaviour in SnapshotForPlayer(playerId))
            if (IsStackLeader(behaviour)) behaviour.OnOwnerTurnStarted();
    }

    public static void NotifyOwnerTurnEnded(int playerId)
    {
        if (AreSkillsEnabled)
            foreach (CharacterStatusBehaviour behaviour in SnapshotForPlayer(playerId))
                if (IsStackLeader(behaviour)) behaviour.OnOwnerTurnEnded();
        CcEffectService.EndOwnerTurn(playerId);
    }

    public static CharacterActiveResult TryUseActive(CharacterActiveRequest request)
    {
        var result = TryUseActiveCore(request);
        QaDebugLog.Skill("액티브 요청", request.PlayerId, request.CasterPieceId,
            request.HasTarget ? request.TargetPlayerId : request.PlayerId,
            request.HasTarget ? request.TargetPieceId :
                TryGet(request.PlayerId, request.CasterPieceId, out var caster) && caster.RequiresCasterPieceSelection
                    ? request.CasterPieceId : -1,
            $"성공={result.Succeeded}, {result.Message}");
        return result;
    }

    private static CharacterActiveResult TryUseActiveCore(CharacterActiveRequest request)
    {
        if (!AreSkillsEnabled)
            return CharacterActiveResult.Failure("Character skills are disabled for the current game settings.");
        if (!TryGet(request.PlayerId, request.CasterPieceId, out CharacterStatusBehaviour behaviour))
            return CharacterActiveResult.Failure(
                $"No character skill is registered for Player {request.PlayerId}, Piece {request.CasterPieceId}.");

        if (!behaviour.HasActiveSkill)
            return CharacterActiveResult.Failure("This character has no active skill.");

        int remainingCooldown = GetRemainingActiveCooldown(request.PlayerId, behaviour.Data);
        if (remainingCooldown > 0)
            return CharacterActiveResult.Failure(
                $"The active skill is on cooldown for {remainingCooldown} more owner turn(s).");

        int skillPointCost = behaviour.ActiveSkillPointCost;
        int currentSkillPoints = GetSkillPoints(request.PlayerId);
        if (currentSkillPoints < skillPointCost)
            return CharacterActiveResult.Failure(
                $"The active skill requires {skillPointCost} skill point(s), " +
                $"but only {currentSkillPoints} are available.");

        int finishedBefore = CcEffectService.CountFinishedPieces(request.PlayerId);
        CharacterActiveResult result = behaviour.TryUseActive(request);
        if (!result.Succeeded) return result;

        if (skillPointCost > 0)
        {
            int previousPoints = GetSkillPoints(request.PlayerId);
            int remainingPoints = previousPoints - skillPointCost;
            SkillPoints[request.PlayerId] = remainingPoints;
            NotifySkillPointChanged(
                request.PlayerId,
                previousPoints,
                remainingPoints,
                -skillPointCost,
                SkillPointChangeSource.ActiveSkillSpend);
        }

        if (behaviour.ActiveCooldownTurns > 0)
        {
            ActiveCooldowns[(request.PlayerId, behaviour.Data)] = behaviour.ActiveCooldownTurns;
        }

        // 결과 처리도 UI와 독립적으로 실행합니다(아이템/테스트/API 호출과 동일한 경로).
        CcEffectService.ResolveActiveResult(request, result, finishedBefore);
        return result;
    }

    // UI와 네비게이팅은 실행 없이 동일한 준비 조건을 조회합니다.
    public static bool CanUseActive(int playerId, int pieceId) =>
        AreSkillsEnabled && TryGet(playerId, pieceId, out CharacterStatusBehaviour status) &&
        status.IsActiveUsableInCurrentPhase() &&
        GetRemainingActiveCooldown(playerId, status.Data) == 0 &&
        GetSkillPoints(playerId) >= status.ActiveSkillPointCost;

    /// <summary>플레이어의 현재 SP를 반환합니다.</summary>
    public static int GetSkillPoints(int playerId)
    {
        if (!AreSkillsEnabled || playerId <= 0) return 0;
        if (!SkillPoints.TryGetValue(playerId, out int points)) return 0;

        return Math.Min(Math.Max(0, points), GetMaxSkillPoints(playerId));
    }

    internal static void ApplyOnlineResources(int playerId, CharacterData character, int points, int cooldown)
    {
        int previous = GetSkillPoints(playerId);
        SkillPoints[playerId] = points;
        if (character != null)
        {
            if (cooldown > 0) ActiveCooldowns[(playerId, character)] = cooldown;
            else ActiveCooldowns.Remove((playerId, character));
        }
        if (previous != points)
            NotifySkillPointChanged(playerId, previous, points, points - previous,
                points < previous ? SkillPointChangeSource.ActiveSkillSpend : SkillPointChangeSource.SkillEffectGain);
    }

    /// <summary>현재 캐릭터의 액티브 필요 SP를 최대 SP로 반환합니다.</summary>
    public static int GetMaxSkillPoints(int playerId)
    {
        if (!AreSkillsEnabled || playerId <= 0) return 0;

        int maximum = 0;
        foreach (KeyValuePair<(int playerId, int pieceId), CharacterStatusBehaviour> entry in Behaviours)
        {
            if (entry.Key.playerId == playerId && entry.Value != null)
                maximum = Math.Max(maximum, entry.Value.ActiveSkillPointCost);
        }

        return maximum;
    }

    public static int GetRemainingActiveCooldown(int playerId, CharacterData character)
    {
        if (playerId <= 0 || character == null) return 0;

        return ActiveCooldowns.TryGetValue((playerId, character), out int remaining)
            ? Math.Max(0, remaining)
            : 0;
    }

    public static bool IsTargetable(int playerId, int pieceId)
    {
        return AreSkillsEnabled && TryGet(playerId, pieceId, out CharacterStatusBehaviour behaviour)
            ? behaviour.IsTargetable
            : CcEffectService.IsTargetable(CcEffectService.GetPiece(playerId, pieceId));
    }

    internal static void RequestSkillPoint(
        int playerId,
        int amount = 1,
        SkillPointChangeSource source = SkillPointChangeSource.SkillEffectGain)
    {
        if (playerId <= 0) throw new ArgumentOutOfRangeException(nameof(playerId));
        if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount));
        if (!AreSkillsEnabled) return;

        int current = GetSkillPoints(playerId);
        int maximum = GetMaxSkillPoints(playerId);
        int gained = Math.Min(amount, maximum - current);
        if (gained <= 0) return;

        int total = current + gained;
        SkillPoints[playerId] = total;
        SkillPointRequested?.Invoke(playerId, gained);
        NotifySkillPointChanged(playerId, current, total, gained, source);
    }

    internal static void EnsureManagerBridges(
        TestYutRuleManager yutRules,
        TestTurnManager turns)
    {
        if (turns != null) settingsOwner = turns;
        if (yutRules != null && BridgedYutManagers.Add(yutRules))
        {
            Func<YutArena.Common.PlayerSlot, (YutResult, float)[]> previous =
                yutRules.ProbabilityTableProvider;
            yutRules.ProbabilityTableProvider = player =>
            {
                (YutResult, float)[] baseTable = previous != null
                    ? previous(player)
                    : DefaultYutProbabilityTable;
                return ModifyYutProbability((int)player, baseTable);
            };
        }

        if (turns != null && BridgedTurnManagers.Add(turns))
        {
            turns.OnTurnStarted += player =>
            {
                if (YutArena.Online.OnlineMatchSession.Current?.IsHost != false) NotifyOwnerTurnStarted((int)player);
            };
            turns.OnTurnEnded += player =>
            {
                if (YutArena.Online.OnlineMatchSession.Current?.IsHost != false) NotifyOwnerTurnEnded((int)player);
            };
        }
    }

    private static bool IsOccupiedByAnother(
        int playerId,
        int pieceId,
        CharacterStatusBehaviour behaviour)
    {
        return Behaviours.TryGetValue((playerId, pieceId), out CharacterStatusBehaviour existing) &&
               existing != null && existing != behaviour;
    }

    private static bool IsStackLeader(CharacterStatusBehaviour behaviour)
    {
        var piece = CcEffectService.GetPiece(behaviour.PlayerId, behaviour.PieceId);
        return piece == CcEffectService.StackLeader(piece);
    }

    private static int FindAvailablePieceId(PlayerController owner)
    {
        for (int pieceId = 0; pieceId < owner.RuntimeData.Pieces.Count; pieceId++)
        {
            if (!Behaviours.ContainsKey((owner.PlayerId, pieceId)) ||
                Behaviours[(owner.PlayerId, pieceId)] == null)
                return pieceId;
        }

        throw new InvalidOperationException(
            $"Player {owner.PlayerId} already has a character component for every piece.");
    }

    private static CharacterStatusBehaviour FindFirstForPlayer(int playerId)
    {
        foreach (KeyValuePair<(int playerId, int pieceId), CharacterStatusBehaviour> entry in Behaviours)
        {
            if (entry.Key.playerId == playerId && entry.Value != null)
                return entry.Value;
        }

        return null;
    }

    private static List<CharacterStatusBehaviour> SnapshotForPlayer(int playerId)
    {
        var result = new List<CharacterStatusBehaviour>();
        foreach (KeyValuePair<(int playerId, int pieceId), CharacterStatusBehaviour> entry in Behaviours)
        {
            if (entry.Key.playerId == playerId && entry.Value != null && !result.Contains(entry.Value))
                result.Add(entry.Value);
        }

        return result;
    }

    private static List<CharacterStatusBehaviour> SnapshotBehaviours()
    {
        var result = new List<CharacterStatusBehaviour>();
        foreach (CharacterStatusBehaviour behaviour in Behaviours.Values)
        {
            if (behaviour != null && !result.Contains(behaviour))
                result.Add(behaviour);
        }

        return result;
    }

    private static void GrantBaseTurnSkillPoint(int playerId)
    {
        CharacterStatusBehaviour character = FindFirstForPlayer(playerId);
        if (character == null || !character.GainsBaseTurnSkillPoint) return;

        RequestSkillPoint(playerId, source: SkillPointChangeSource.BaseTurnGain);
    }

    private static void NotifySkillPointChanged(
        int playerId,
        int previousPoints,
        int currentPoints,
        int delta,
        SkillPointChangeSource source)
    {
        SkillPointChanged?.Invoke(new SkillPointChange(
            playerId,
            previousPoints,
            currentPoints,
            GetMaxSkillPoints(playerId),
            delta,
            source));
    }

    private static void TickActiveCooldowns(int playerId)
    {
        var keys = new List<(int playerId, CharacterData character)>();
        foreach ((int ownerId, CharacterData character) key in ActiveCooldowns.Keys)
        {
            if (key.ownerId == playerId)
                keys.Add(key);
        }

        foreach ((int ownerId, CharacterData character) key in keys)
        {
            int remaining = ActiveCooldowns[key];
            if (remaining <= 1)
                ActiveCooldowns.Remove(key);
            else
                ActiveCooldowns[key] = remaining - 1;
        }
    }
}

/// <summary>
/// 잡기 판정 전에 캐릭터가 인게임 시스템에 반환하는 결정입니다.
/// PieceMovementManager는 실제 상태를 바꾸기 전에 이 값을 확인해야 합니다.
/// </summary>
public enum CharacterCaptureDecision
{
    Proceed = 0,
    Prevent,
    LimitRetireToAttackingCount, // 기존 직렬화/외부 API 호환용. 현재 캐릭터는 부분 퇴장을 반환하지 않습니다.
    ConsumeCloneWithoutBonus,
    ConvertToParts
}

public readonly struct CharacterMoveRequest
{
    public CharacterMoveRequest(
        int playerId,
        int pieceId,
        int moveCount,
        bool isFirstBoardMove,
        bool isActiveSkillMove = false)
    {
        PlayerId = playerId;
        PieceId = pieceId;
        MoveCount = moveCount;
        IsFirstBoardMove = isFirstBoardMove;
        IsActiveSkillMove = isActiveSkillMove;
    }

    public int PlayerId { get; }
    public int PieceId { get; }
    public int MoveCount { get; }
    public bool IsFirstBoardMove { get; }
    public bool IsActiveSkillMove { get; }
}

public readonly struct CharacterCaptureRequest
{
    public CharacterCaptureRequest(
        int attackerPlayerId,
        int attackerPieceId,
        int targetPlayerId,
        int targetPieceId,
        int attackingPieceCount,
        bool wouldGrantExtraThrow)
    {
        AttackerPlayerId = attackerPlayerId;
        AttackerPieceId = attackerPieceId;
        TargetPlayerId = targetPlayerId;
        TargetPieceId = targetPieceId;
        AttackingPieceCount = Math.Max(1, attackingPieceCount);
        WouldGrantExtraThrow = wouldGrantExtraThrow;
    }

    public int AttackerPlayerId { get; }
    public int AttackerPieceId { get; }
    public int TargetPlayerId { get; }
    public int TargetPieceId { get; }
    public int AttackingPieceCount { get; }
    public bool WouldGrantExtraThrow { get; }
}

/// <summary>
/// UI가 캐릭터에게 전달하는 스킬 요청입니다.
/// CharacterSkillRegistry가 SP/쿨타임을, 캐릭터가 단계/대상을 검증합니다.
/// </summary>
public readonly struct CharacterActiveRequest
{
    public CharacterActiveRequest(
        int playerId,
        int casterPieceId,
        int targetPlayerId = -1,
        int targetPieceId = -1,
        YutResult selectedYutResult = YutResult.None)
    {
        PlayerId = playerId;
        CasterPieceId = casterPieceId;
        TargetPlayerId = targetPlayerId;
        TargetPieceId = targetPieceId;
        SelectedYutResult = selectedYutResult;
    }

    public int PlayerId { get; }
    public int CasterPieceId { get; }
    public int TargetPlayerId { get; }
    public int TargetPieceId { get; }
    public YutResult SelectedYutResult { get; }
    public bool HasTarget => TargetPlayerId > 0 && TargetPieceId >= 0;
}

public readonly struct CharacterActiveResult
{
    private CharacterActiveResult(
        bool succeeded, string message, bool suppressExtraThrow, bool endTurnAfterResolution)
    {
        Succeeded = succeeded;
        Message = message ?? string.Empty;
        SuppressExtraThrow = suppressExtraThrow;
        EndTurnAfterResolution = endTurnAfterResolution;
    }

    public bool Succeeded { get; }
    public string Message { get; }
    public bool SuppressExtraThrow { get; }
    public bool EndTurnAfterResolution { get; }

    public static CharacterActiveResult Success(
        string message = "",
        bool suppressExtraThrow = false,
        bool endTurnAfterResolution = false)
    {
        return new CharacterActiveResult(true, message, suppressExtraThrow, endTurnAfterResolution);
    }

    public static CharacterActiveResult Failure(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
            throw new ArgumentException("A failure result requires a message.", nameof(message));

        return new CharacterActiveResult(false, message, false, false);
    }
}

public readonly struct CharacterPieceReference
{
    public CharacterPieceReference(
        PlayerController player,
        PlayerRuntimeData.PieceRuntimeData piece)
    {
        Player = player ?? throw new ArgumentNullException(nameof(player));
        Piece = piece ?? throw new ArgumentNullException(nameof(piece));
    }

    public PlayerController Player { get; }
    public PlayerRuntimeData.PieceRuntimeData Piece { get; }
}

public readonly struct CharacterMoveRecord
{
    public CharacterMoveRecord(
        int playerId,
        int pieceId,
        BoardTileId from,
        BoardTileId to,
        IReadOnlyList<BoardTileId> path,
        bool ignoresInstalledItems = false,
        bool isSimpleMove = false)
    {
        PlayerId = playerId;
        PieceId = pieceId;
        From = from;
        To = to;
        Path = path ?? Array.Empty<BoardTileId>();
        IgnoresInstalledItems = ignoresInstalledItems;
        IsSimpleMove = isSimpleMove;
    }

    public int PlayerId { get; }
    public int PieceId { get; }
    public BoardTileId From { get; }
    public BoardTileId To { get; }
    public IReadOnlyList<BoardTileId> Path { get; }
    public bool IgnoresInstalledItems { get; }
    public bool IsSimpleMove { get; }
}

public enum CharacterSkillInputStep
{
    Caster,
    Target,
    Confirm
}
