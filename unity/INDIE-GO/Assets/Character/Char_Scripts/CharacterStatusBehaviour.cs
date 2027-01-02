using System;
using System.Collections.Generic;
using UnityEngine;
using YutArena.Common;
using YutArena.InGame;
using YutArena.Managers;
using YutArena.Managers.GameProgress;

/// <summary>
/// 캐릭터 말 프리팹의 공통 스킬 기반 클래스입니다.
/// 네 개의 말은 각각 이 컴포넌트를 가지며 PlayerId/PieceId로 레지스트리에 등록됩니다.
/// SP와 액티브 쿨타임은 CharacterSkillRegistry가 플레이어 단위로 검증합니다.
/// </summary>
public abstract class CharacterStatusBehaviour : MonoBehaviour
{
    [SerializeField] private CharacterData characterData;
    [Tooltip("-1이면 부모 PlayerController 아래 등록 순서로 PieceId를 자동 배정합니다.")]
    [SerializeField] private int pieceId = -1;

    private GameObject spawnedVisualModel;
    private bool boardVisualLifetimeManaged;
    private bool boardVisualRequested;
    private bool isRegistered;
    private int remainingPassiveCooldownTurns;

    public CharacterData Data => characterData;
    public CharacterSkillStatus PassiveStatus =>
        characterData != null ? characterData.passive_Status : CharacterSkillStatus.None;
    public CharacterSkillStatus ActiveStatus =>
        characterData != null ? characterData.active_Status : CharacterSkillStatus.None;
    public bool HasActiveSkill => characterData != null && characterData.HasActiveSkill;
    public int ActiveCooldownTurns =>
        characterData != null ? Mathf.Max(0, characterData.active_CooldownTurns) : 0;
    public int ActiveSkillPointCost =>
        characterData != null ? Mathf.Max(0, characterData.active_SkillPointCost) : 0;
    public virtual bool GainsBaseTurnSkillPoint => true;
    public int PassiveCooldownTurns =>
        characterData != null ? Mathf.Max(0, characterData.passive_CooldownTurns) : 0;
    public int RemainingPassiveCooldownTurns => remainingPassiveCooldownTurns;
    public bool IsPassiveReady => CharacterSkillRegistry.AreSkillsEnabled && remainingPassiveCooldownTurns <= 0;
    public int PlayerId => Owner != null ? Owner.PlayerId : -1;
    public int PieceId => pieceId;

    // 스킬 처리 오브젝트와 실제 3D 외형의 수명을 분리합니다.
    // 비활성 부모 아래에서 생성한 직후 호출하여 Awake에서도 외형을 미리 만들지 않습니다.
    internal void ManageBoardVisualLifetime(int runtimePieceId)
    {
        pieceId = runtimePieceId;
        boardVisualLifetimeManaged = true;
        boardVisualRequested = false;
    }

    internal void SetBoardVisualActive(bool active)
    {
        boardVisualLifetimeManaged = true;
        boardVisualRequested = active;
        if (active)
            EnsureVisualModel();
        else if (spawnedVisualModel != null)
        {
            ReleaseBoardVisual(spawnedVisualModel);
            spawnedVisualModel = null;
        }
    }

    internal void SetBoardVisualTransform(Vector3 localPosition, Quaternion localRotation, Vector3 localScale)
    {
        if (spawnedVisualModel == null) return;
        Transform visualTransform = spawnedVisualModel.transform;
        visualTransform.SetLocalPositionAndRotation(localPosition, localRotation);
        visualTransform.localScale = localScale;
    }

    internal void SetBoardVisualRotation(Quaternion localRotation)
    {
        if (spawnedVisualModel != null)
            spawnedVisualModel.transform.localRotation = localRotation;
    }

    internal static void ReleaseBoardVisual(GameObject visual)
    {
        if (visual == null) return;
        visual.SetActive(false);
        if (Application.isPlaying) Destroy(visual);
        else DestroyImmediate(visual);
    }
    public virtual bool IsTargetable => TryGetPiece(out var piece) && CcEffectService.IsTargetable(piece);
    public virtual bool IsImmuneToEffect(CcDefine type) =>
        CharacterSkillRegistry.AreSkillsEnabled &&
        characterData != null && characterData.passive_Immunities != null &&
        Array.IndexOf(characterData.passive_Immunities, type) >= 0;
    internal virtual bool TryReplaceRetire(PlayerRuntimeData.PieceRuntimeData piece) => false;
    internal virtual bool TryApplyWindMove(PlayerRuntimeData.PieceRuntimeData piece) => false;
    //수정: 플레이어 전체 규칙에 적용되는 액티브는 UI에서 사용자 말을 선택하지 않아도 됩니다.
    public virtual bool RequiresCasterPieceSelection => true;
    public virtual bool RequiresTargetPieceSelection => false;
    public virtual bool ResetsPassiveOnBoardReentry => false;

    internal void PrepareForBoardReentry()
    {
        if (!ResetsPassiveOnBoardReentry) return;
        ResetPassiveCooldown();
        OnPieceRetired();
    }

    public virtual bool CanSelectAsActiveCaster(
        PlayerRuntimeData.PieceRuntimeData piece)
    {
        if (!CcEffectService.CanUseSkill(piece))
            return false;

        // 이동이 포함된 스킬은 속박 중 선택하지 않습니다. 확률/배율 예약과 순수 공격은 허용합니다.
        if (characterData != null && characterData.active_Effects != null &&
            Array.Exists(characterData.active_Effects, effect => effect != null &&
                (effect.id == CcDefine.Move_plus || effect.id == CcDefine.Peace_move ||
                 effect.id == CcDefine.Move_end)) && !CcEffectService.CanMove(piece))
            return false;

        return !RequiresCasterPieceSelection || piece.State == PieceState.InBoard;
    }

    protected PlayerController Owner { get; private set; }
    protected PlayerManager Players { get; private set; }
    protected PieceMovementManager Movement { get; private set; }
    protected TestTurnManager Turns { get; private set; }
    protected TestYutRuleManager YutRules { get; private set; }

    protected virtual void Awake()
    {
        ValidateCharacterData();
        EnsureVisualModel();
    }

    protected virtual void OnEnable()
    {
        TryRegisterRuntime();
    }

    protected virtual void Start()
    {
        TryRegisterRuntime();
    }

    private void Update()
    {
        // 프리팹이 PlayerController.Initialize보다 먼저 활성화될 수 있으므로 등록될 때까지만 재시도합니다.
        if (!isRegistered) TryRegisterRuntime();
    }

    protected virtual void OnDisable()
    {
        CharacterSkillRegistry.Unregister(this);
        isRegistered = false;
    }

    /// <summary>
    /// 런타임에 다른 CharacterData를 주입해야 할 때 사용합니다.
    /// 동일 프리팹을 풀링할 경우 기존 외형을 정리한 뒤 새 외형을 생성합니다.
    /// </summary>
    public void Initialize(CharacterData data)
    {
        if (data == null)
            throw new ArgumentNullException(nameof(data), "CharacterData cannot be null.");

        if (characterData == data && spawnedVisualModel != null)
            return;

        characterData = data;

        if (spawnedVisualModel != null)
            Destroy(spawnedVisualModel);

        spawnedVisualModel = null;
        EnsureVisualModel();
    }

    public bool TryGetPassiveStatus(out CharacterSkillStatus status)
    {
        status = PassiveStatus;
        return status != CharacterSkillStatus.None;
    }

    public bool TryGetActiveStatus(out CharacterSkillStatus status)
    {
        status = ActiveStatus;
        return status != CharacterSkillStatus.None;
    }

    public virtual int ModifyMoveCount(CharacterMoveRequest request)
    {
        return TryGetPiece(out var piece) ? CcEffectService.ResolveMove(piece, request) : request.MoveCount;
    }

    // Preview must never consume a CC, first-move flag or next-throw reservation.
    public virtual int PreviewMoveCount(int moveCount, YutThrowData result)
    {
        return TryGetPiece(out var piece) && piece.Cc.Get(CcDefine.Move_scale) is CcState scale
            ? moveCount * scale.Value : moveCount;
    }

    public virtual (YutResult, float)[] ModifyYutProbability(
        (YutResult, float)[] currentTable)
    {
        return CcEffectService.ResolveProbability(PlayerId, currentTable);
    }

    public virtual bool ShouldGrantExtraThrow(YutResult result, bool defaultValue)
    {
        return defaultValue;
    }

    public virtual CharacterCaptureDecision EvaluateIncomingCapture(CharacterCaptureRequest request)
    {
        return TryGetPiece(out var piece)
            ? CcEffectService.ResolveCapture(piece, request)
            : CharacterCaptureDecision.Proceed;
    }

    public virtual void OnPieceEnteredBoard() { }
    public virtual void OnPieceRetired() { }
    public virtual void OnMoveCompleted(CharacterMoveRecord record) { }
    public virtual void OnAnyPieceMoveCompleted(CharacterMoveRecord record) { }
    public virtual void OnCaptureCompleted(CharacterCaptureRequest request) { }

    public virtual void OnOwnerTurnStarted()
    {
        if (remainingPassiveCooldownTurns > 0)
            remainingPassiveCooldownTurns--;

    }

    public virtual void OnOwnerTurnEnded() { }

    public CharacterActiveResult TryUseActive(CharacterActiveRequest request)
    {
        if (!CharacterSkillRegistry.AreSkillsEnabled)
            return CharacterActiveResult.Failure("Character skills are disabled for the current game settings.");
        if (!isRegistered)
            return CharacterActiveResult.Failure("Character skill runtime is not registered.");
        if (request.PlayerId != PlayerId || request.CasterPieceId != PieceId)
            return CharacterActiveResult.Failure("Active request does not match this character piece.");
        if (Turns == null)
            return CharacterActiveResult.Failure("Turn manager is not available.");
        if (Turns.CurrentTurn == null || Turns.CurrentTurn.isGameEnded ||
            (int)Turns.CurrentTurn.currentPlayer != PlayerId)
            return CharacterActiveResult.Failure("The active skill can be used only during its owner's turn.");
        if (!CanUseActiveDuringPhase(Turns.CurrentTurn.currentPhase))
            return CharacterActiveResult.Failure(
                $"The active skill cannot be used during {Turns.CurrentTurn.currentPhase}.");
        if (!TryGetPiece(out PlayerRuntimeData.PieceRuntimeData caster))
            return CharacterActiveResult.Failure("Caster piece runtime data is missing.");
        if (caster.State == PieceState.Goal)
            return CharacterActiveResult.Failure("A goal piece cannot use an active skill.");

        if (!CcEffectService.CanUseSkill(caster))
            return CharacterActiveResult.Failure("Stun, Silence, Parts or a carried piece prevents skill use.");
        if (!CanSelectAsActiveCaster(caster))
            return CharacterActiveResult.Failure("This piece cannot be selected as the active caster.");

        // 효과 설정 오류는 실행 전에 차단합니다. 일부 대상에 효과를 준 뒤 실패하지 않도록 합니다.
        if (characterData == null || characterData.active_Effects == null ||
            characterData.active_Effects.Length == 0 ||
            Array.Exists(characterData.active_Effects, effect => effect == null || !effect.IsValid))
            return CharacterActiveResult.Failure("CharacterData active effect settings are missing or invalid.");

        return ExecuteActive(request, caster);
    }

    public bool IsActiveUsableInCurrentPhase()
    {
        return CharacterSkillRegistry.AreSkillsEnabled && isRegistered &&
               HasActiveSkill &&
               Turns != null &&
               Turns.CurrentTurn != null &&
               !Turns.CurrentTurn.isGameEnded &&
               (int)Turns.CurrentTurn.currentPlayer == PlayerId &&
               CanUseActiveDuringPhase(Turns.CurrentTurn.currentPhase) &&
               TryGetPiece(out var piece) && CanSelectAsActiveCaster(piece) &&
               characterData.active_Effects != null && characterData.active_Effects.Length > 0 &&
               Array.TrueForAll(characterData.active_Effects, effect => effect != null && effect.IsValid);
    }

    /// <summary>
    /// 수호의 부적처럼 다른 캐릭터가 부여하는 일회성 보호에 사용합니다.
    /// remainingOwnerTurns=1이면 보호받는 플레이어의 다음 턴 시작까지 유지됩니다.
    /// </summary>
    public void GrantProtection(int charges, int remainingOwnerTurns)
    {
        if (charges <= 0) throw new ArgumentOutOfRangeException(nameof(charges));
        if (remainingOwnerTurns <= 0) throw new ArgumentOutOfRangeException(nameof(remainingOwnerTurns));

        if (TryGetPiece(out var piece))
            CcEffectService.Apply(piece, CcDefine.protect, remainingOwnerTurns,
                sourcePlayerId: PlayerId, sourcePieceId: PieceId, charges: charges);
    }

    protected virtual CharacterActiveResult ExecuteActive(
        CharacterActiveRequest request,
        PlayerRuntimeData.PieceRuntimeData caster)
    {
        return CharacterActiveResult.Failure(
            $"{GetType().Name} has no implemented active skill.");
    }

    protected virtual bool CanUseActiveDuringPhase(TurnPhase phase)
    {
        // 모든 캐릭터는 첫 던지기 전부터 입력 가능한 두 대기 단계에서 사용합니다.
        return IsPlayerInputPhase(phase);
    }

    protected static bool IsPlayerInputPhase(TurnPhase phase) =>
        phase == TurnPhase.WaitThrow || phase == TurnPhase.WaitAction;

    protected bool TryStartPassiveCooldown()
    {
        if (!IsPassiveReady) return false;

        remainingPassiveCooldownTurns = PassiveCooldownTurns;

        return true;
    }

    protected void ResetPassiveCooldown()
    {
        remainingPassiveCooldownTurns = 0;
    }

    protected bool TryGetPiece(out PlayerRuntimeData.PieceRuntimeData piece)
    {
        if (Owner != null && Owner.TryGetPieceData(pieceId, out piece))
            return true;

        piece = null;
        return false;
    }

    protected bool TryGetPiece(
        int playerId,
        int targetPieceId,
        out CharacterPieceReference reference)
    {
        return CharacterBoardUtility.TryGetPiece(
            Players,
            playerId,
            targetPieceId,
            out reference);
    }

    protected int GetStackPieceCount(PlayerRuntimeData.PieceRuntimeData caster)
    {
        if (caster == null || Owner == null || Owner.RuntimeData == null)
            return 1;
        if (!caster.IsStacked)
            return 1;

        int count = 0;
        foreach (PlayerRuntimeData.PieceRuntimeData piece in Owner.RuntimeData.Pieces)
        {
            if (piece.State == PieceState.InBoard &&
                piece.StackGroupId == caster.StackGroupId)
            {
                count++;
            }
        }

        return Mathf.Max(1, count);
    }

    protected CharacterEffectDefinition PassiveEffect(int index = 0) =>
        EffectAt(characterData != null ? characterData.passive_Effects : null, index);

    protected CharacterEffectDefinition ActiveEffect(int index = 0) =>
        EffectAt(characterData != null ? characterData.active_Effects : null, index);

    protected int ActiveRange => characterData != null ? characterData.active_Range : 0;

    private CharacterEffectDefinition EffectAt(CharacterEffectDefinition[] effects, int index)
    {
        if (effects != null && index >= 0 && index < effects.Length && effects[index] != null)
            return effects[index];
        Debug.LogError($"[CharacterSkill] {GetType().Name}: effect slot {index} is missing in CharacterData.", this);
        return null;
    }

    // 대상 조건은 스킬별로 검사합니다. protect 자체에는 '자신 금지' 같은 캐릭터 규칙이 없습니다.
    protected virtual bool CanReceivePassiveEffect(PlayerRuntimeData.PieceRuntimeData target, int index) => true;

    internal bool TryApplyPassiveEffect(PlayerRuntimeData.PieceRuntimeData target, int index = 0,
        IReadOnlyList<BoardTileId> path = null, int? amount = null)
    {
        target = CcEffectService.StackLeader(target);
        return target != null && CanReceivePassiveEffect(target, index) &&
            ApplyConfiguredEffect(PassiveEffect(index), target, path, amount, "패시브");
    }

    protected bool ApplyPassiveEffect(int index = 0, PlayerRuntimeData.PieceRuntimeData target = null,
        IReadOnlyList<BoardTileId> path = null, int? amount = null) =>
        TryApplyPassiveEffect(target ?? CcEffectService.GetPiece(PlayerId, PieceId), index, path, amount);

    protected bool ApplyActiveEffect(int index = 0, PlayerRuntimeData.PieceRuntimeData target = null,
        IReadOnlyList<BoardTileId> path = null, int? amount = null) =>
        ApplyConfiguredEffect(ActiveEffect(index),
            target ?? CcEffectService.GetPiece(PlayerId, PieceId), path, amount, "액티브 효과");

    private bool ApplyConfiguredEffect(CharacterEffectDefinition effect,
        PlayerRuntimeData.PieceRuntimeData target, IReadOnlyList<BoardTileId> path, int? amount, string kind)
    {
        if (!CharacterSkillRegistry.AreSkillsEnabled || effect == null || !effect.IsValid) return false;
        // 이동/퇴장 뒤에도 적용 당시 대상과 위치를 정확히 남깁니다.
        var leader = QaDebugLog.Enabled ? CcEffectService.StackLeader(target) : null;
        var owner = CcEffectService.FindOwner(leader);
        string targets = QaDebugLog.Stack(owner != null ? owner.PlayerId : -1, leader);
        var from = leader != null ? leader.CurrentTileId : BoardTileId.None;
        bool applied = CcEffectService.Apply(target, effect.id, effect.ownerTurnTicks, amount ?? effect.amount,
            PlayerId, PieceId, path, effect.isSimpleMove, effect.charges, effect.ignoresInstalledItems);
        if (QaDebugLog.Enabled)
            QaDebugLog.Event($"[{kind}] {QaDebugLog.Piece(PlayerId, PieceId)} -> {targets} | " +
                $"스킬={(kind == "패시브" ? characterData.passive_Name : characterData.active_Name)}, " +
                $"요청효과={CcEffectService.GetSkillId(effect.id)}, 처리성공={applied}, 값={amount ?? effect.amount}, " +
                $"턴={effect.ownerTurnTicks}, 결과상태={leader?.State}, 위치={from}->{leader?.CurrentTileId}");
        return applied;
    }

    // 발동 조건과 선택 순서는 스킬이 정의하고 UI는 입력/강조만 담당합니다.
    public virtual CharacterSkillInputStep GetNextInputStep(bool selectionStarted,
        bool hasCaster, bool hasTarget)
    {
        if (RequiresCasterPieceSelection && !hasCaster)
            return CharacterSkillInputStep.Caster;
        if (RequiresTargetPieceSelection && !hasTarget)
            return CharacterSkillInputStep.Target;
        return CharacterSkillInputStep.Confirm;
    }

    public virtual bool CanSelectActiveTarget(int targetPlayerId, int targetPieceId)
    {
        return !CharacterBoardUtility.AreAllies(PlayerId, targetPlayerId) &&
            TryGetPiece(targetPlayerId, targetPieceId, out var target) &&
            target.Piece.State == PieceState.InBoard &&
            CcEffectService.IsTargetable(target.Piece);
    }

    private void TryRegisterRuntime()
    {
        if (isRegistered) return;

        Owner = GetComponentInParent<PlayerController>(true);
        if (Owner == null || !Owner.IsInitialized || Owner.RuntimeData == null)
            return;

        Players = FindFirstObjectByType<PlayerManager>();
        Movement = FindFirstObjectByType<PieceMovementManager>();
        Turns = FindFirstObjectByType<TestTurnManager>();
        YutRules = FindFirstObjectByType<TestYutRuleManager>();

        try
        {
            pieceId = CharacterSkillRegistry.Register(Owner, pieceId, this);
            CharacterSkillRegistry.EnsureManagerBridges(YutRules, Turns);
            isRegistered = true;
        }
        catch (Exception exception)
        {
            Debug.LogError($"{GetType().Name}: runtime registration failed. {exception.Message}", this);
            enabled = false;
        }
    }

    private void ValidateCharacterData()
    {
        if (characterData == null)
        {
            Debug.LogError(
                $"{GetType().Name}: CharacterData is not assigned. " +
                "Skill status lookup and visual creation will be skipped.",
                this);
        }
    }

    internal static bool IsVisualOnlyPrefab(GameObject prefab) =>
        prefab != null && prefab.GetComponentInChildren<CharacterStatusBehaviour>(true) == null;

    private void EnsureVisualModel()
    {
        if (boardVisualLifetimeManaged && !boardVisualRequested) return;
        if (characterData == null || characterData.visualModelPrefab == null || spawnedVisualModel != null)
            return;

        // 에셋 프리팹과 런타임 인스턴스는 서로 다른 객체입니다.
        // Instantiate가 자식의 Awake를 실행하기 전에 Status가 포함된 말 프리팹을 차단합니다.
        // 외형에는 메시/렌더러만 사용하고 스킬 컴포넌트는 원래 말 하나에만 둡니다.
        if (!IsVisualOnlyPrefab(characterData.visualModelPrefab))
        {
            Debug.LogError(
                $"{GetType().Name}: {characterData.name}.visualModelPrefab references a character piece " +
                $"({characterData.visualModelPrefab.name}). Assign a visual model without CharacterStatusBehaviour.",
                this);
            return;
        }

        spawnedVisualModel = Instantiate(characterData.visualModelPrefab, transform);
        spawnedVisualModel.transform.SetLocalPositionAndRotation(
            Vector3.zero,
            Quaternion.Euler(0f, 0f, 0f));
        spawnedVisualModel.transform.localScale = Vector3.one * 2f;
        DebugPieceView.EnsureSelectionCollider(spawnedVisualModel);
    }
}
