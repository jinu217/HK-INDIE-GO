using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using YutArena.Common;
using YutArena.InGame;
using YutArena.Managers;
using YutArena.Managers.GameProgress;

/// <summary>
/// Owns piece/skill selection flow, not movement or skill effects. The existing
/// turn manager executes moves; MoveDestinationSelector only displays hints.
/// Installed by the navigation view, without scene or prefab edits.
/// </summary>
public sealed class CharacterPieceInteractionController : MonoBehaviour
{
    private MoveDestinationSelector navigation;
    private TestTurnManager turns;
    private PlayerManager players;
    private PieceMovementManager movement;
    private ActiveSkillButtonController activeButton;
    private int selectedPieceId = -1;
    private int selectedPlayerId = -1;
    private DebugPieceView selectedView;
    private bool subscribed;
    private bool refreshing;
    private string renderedState;

    public int SelectedPieceId => selectedPieceId;

    public void Initialize(MoveDestinationSelector view)
    {
        navigation = view;
        navigation.BindWaitingPieceSelection(CanSelectWaitingPiece, TrySelectWaitingPiece);
        ResolveDependencies();
        RefreshNavigation();
    }

    private void OnEnable()
    {
        ResolveDependencies();
        if (navigation != null)
            navigation.BindWaitingPieceSelection(CanSelectWaitingPiece, TrySelectWaitingPiece);
        InvalidateNavigation();
    }

    public void InvalidateNavigation()
    {
        renderedState = null;
        RefreshNavigation();
    }

    private void OnDisable()
    {
        if (subscribed && turns != null)
        {
            turns.OnPendingResultsChanged -= HandlePendingResultsChanged;
            turns.OnTurnPhaseChanged -= HandlePhaseChanged;
            turns.OnTurnEnded -= HandleTurnEnded;
        }
        subscribed = false;
        ResetFocus();
        BindActiveButton(null);
        ClearPieceSelection();
        if (navigation != null)
        {
            navigation.BindWaitingPieceSelection(null, null);
            navigation.ClearAll();
        }
        renderedState = null;
    }

    private void ResolveDependencies()
    {
        if (turns == null) turns = FindFirstObjectByType<TestTurnManager>();
        if (players == null) players = FindFirstObjectByType<PlayerManager>();
        if (movement == null) movement = FindFirstObjectByType<PieceMovementManager>();
        if (!subscribed && turns != null)
        {
            turns.OnPendingResultsChanged += HandlePendingResultsChanged;
            turns.OnTurnPhaseChanged += HandlePhaseChanged;
            turns.OnTurnEnded += HandleTurnEnded;
            subscribed = true;
        }
        if (activeButton == null) BindActiveButton(FindFirstObjectByType<ActiveSkillButtonController>());
    }

    private void BindActiveButton(ActiveSkillButtonController button)
    {
        if (activeButton == button) return;
        if (activeButton != null)
        {
            activeButton.SelectionChanged -= RefreshNavigation;
            activeButton.SkillUseCompleted -= HandleSkillCompleted;
        }
        activeButton = button;
        if (activeButton != null)
        {
            activeButton.SelectionChanged += RefreshNavigation;
            activeButton.SkillUseCompleted += HandleSkillCompleted;
        }
    }

    private bool CanAcceptInput => navigation != null && navigation.isActiveAndEnabled &&
        turns != null && turns.CurrentTurn != null && !turns.CurrentTurn.isGameEnded &&
        LocalSelectionInput.SharedInputAvailable &&
        (turns.CurrentTurn.currentPhase == TurnPhase.WaitThrow ||
         turns.CurrentTurn.currentPhase == TurnPhase.WaitAction);

    private bool SkillSelectionActive => activeButton != null &&
        (activeButton.IsSelectingCaster || activeButton.IsSelectingTarget);

    private YutArena.UI.InGameUIManager hud;
    private readonly List<int> waiting = new List<int>();
    private readonly List<DebugPieceView> board = new List<DebugPieceView>();
    private int cursor;
    private bool padFocused;

    private void ResetFocus()
    {
        cursor = 0;
        if (!padFocused) return;
        padFocused = false;
        if (hud != null) hud.FocusWaitingPiece(-1);
        if (navigation != null) navigation.FocusGamepad(null, null);
    }

    private void CancelSelection()
    {
        ResetFocus();
        if (SkillSelectionActive) activeButton.CancelSkillSelection();
        ClearPieceSelection();
        activeButton?.ClearCasterPiece();
        RefreshNavigation();
    }

    private void MoveTo(MoveMarker destination)
    {
        if (destination == null || destination.PieceId != selectedPieceId || !CanMovePiece(selectedPieceId)) return;
        turns.RequestMovePiece(selectedPieceId, destination.Result);
        ClearPieceSelection();
        activeButton?.ClearCasterPiece();
    }

    // 현재 사람의 패드 하나만 사용한다. 스킬 확정, 던지기, 말/목적지 확정은 같은 A를 공유한다.
    private bool HandleDeviceInput()
    {
        int owner = (int)turns.CurrentTurn.currentPlayer;
        int person = turns.CurrentPerson == PlayerSlot.None ? owner : (int)turns.CurrentPerson;
        int index = person - 1;
        var pad = LocalSelectionInput.GetInputGamepad(index);
        if (hud == null) hud = FindFirstObjectByType<YutArena.UI.InGameUIManager>();
        if (pad == null || LocalSelectionInput.JoinedThisFrame(index))
        {
            ResetFocus();
            if (LocalSelectionInput.UsesKeyboard(index) && GameInput.Pressed(GameAction.CharacterInfo))
            {
                if (hud != null) hud.ToggleCharacterInfo(owner);
                return true;
            }
            return false;
        }

        if (pad.rightStickButton.wasPressedThisFrame)
        {
            if (hud != null) hud.ToggleCharacterInfo(owner);
            return true;
        }
        if (GameInput.UiPressed(UiAction.Cancel, pad))
        {
            if (hud == null || !hud.CloseCharacterInfo()) CancelSelection();
            return true;
        }
        if (pad.buttonWest.wasPressedThisFrame)
        {
            if (hud != null) hud.CloseCharacterInfo();
            if (activeButton != null) activeButton.UseFromGamepad();
            return true;
        }

        bool submit = GameInput.UiPressed(UiAction.Submit, pad);
        if (!SkillSelectionActive && turns.CurrentTurn.currentPhase == TurnPhase.WaitThrow)
        {
            if (!GameInput.Pressed(GameAction.Throw, pad)) return false;
            if (hud != null) hud.CloseCharacterInfo();
            turns.RequestThrow();
            return true;
        }
        int step = GameInput.UiPressed(UiAction.Left, pad) || GameInput.UiPressed(UiAction.Up, pad) ? -1 :
            GameInput.UiPressed(UiAction.Right, pad) || GameInput.UiPressed(UiAction.Down, pad) ? 1 : 0;
        bool destination = !SkillSelectionActive && navigation.DestinationCount > 0;
        int count = destination ? navigation.DestinationCount : waiting.Count + board.Count;
        if (count == 0) return false;
        if (!padFocused || step != 0)
        {
            cursor = (cursor + step + count) % count;
            padFocused = true;
            bool inHand = !destination && cursor < waiting.Count;
            if (hud != null) hud.FocusWaitingPiece(inHand ? waiting[cursor] : -1);
            navigation.FocusGamepad(destination || inHand ? null : board[cursor - waiting.Count],
                destination ? navigation.GetDestination(cursor) : null);
        }
        if (!submit) return step != 0;
        if (hud != null) hud.CloseCharacterInfo();
        if (destination) MoveTo(navigation.GetDestination(cursor));
        else if (cursor < waiting.Count) TrySelectWaitingPiece(owner, waiting[cursor]);
        else
        {
            var view = board[cursor - waiting.Count];
            if (SkillSelectionActive)
            {
                if (activeButton.TrySelectSkillPiece(view) && activeButton.IsSelectingCaster)
                    activeButton.UseFromGamepad();
            }
            else if (view != null && CanSelectPiece(owner, view.PieceId))
                SelectPiece(owner, view.PieceId, view);
        }
        RefreshNavigation();
        return true;
    }

    private void Update()
    {
        ResolveDependencies();
        RefreshNavigation();
        if (!CanAcceptInput || HandleDeviceInput()) return;
        if (Mouse.current == null || Camera.main == null) return;
        Vector2 pointer = GameInput.PointerPosition;
        if (!padFocused) navigation.HoverAt(Camera.main, pointer);
        if (GameInput.Pressed(GameAction.Cancel))
        {
            if (hud == null || !hud.CloseCharacterInfo()) CancelSelection();
            return;
        }
        GameAction inputAction = SkillSelectionActive ? GameAction.SelectSkillTarget :
            selectedPieceId >= 0 ? GameAction.SelectDestination : GameAction.SelectPiece;
        if (!GameInput.Pressed(inputAction) ||
            (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) ||
            (SkillSelectionActive && activeButton.SelectionStartedThisFrame)) return;

        bool pickedArrow = navigation.TryPickPieceMarker(Camera.main, pointer, out var view);
        if (SkillSelectionActive)
        {
            if (!pickedArrow) TryFindPiece(Camera.main, pointer, IsSkillCandidate, out view);
            if (view != null) activeButton.TrySelectSkillPiece(view);
            else if (!DebugPieceView.TryFindAtScreenPosition(Camera.main, pointer, out _))
            {
                activeButton.CancelSkillSelection();
                ClearPieceSelection();
            }
            RefreshNavigation();
            return;
        }

        if (pickedArrow && CanSelectPiece(view.PlayerId, view.PieceId))
            SelectPiece(view.PlayerId, view.PieceId, view);
        else if (selectedPieceId >= 0 && turns.CurrentTurn.currentPhase == TurnPhase.WaitAction &&
                 navigation.TryPickDestination(Camera.main, pointer, out var destination))
            MoveTo(destination);
        else if (TryFindPiece(Camera.main, pointer,
                     candidate => CanSelectPiece(candidate.PlayerId, candidate.PieceId), out view))
            SelectPiece(view.PlayerId, view.PieceId, view);
        else
        {
            ClearPieceSelection();
            activeButton?.ClearCasterPiece();
        }
        RefreshNavigation();
    }

    public bool CanSelectWaitingPiece(int playerId, int pieceId) =>
        CanAcceptInput && !SkillSelectionActive &&
        players != null && players.TryGetPlayer(playerId, out var player) &&
        player.TryGetPieceData(pieceId, out var piece) && piece.State == PieceState.Waiting &&
        playerId == (int)turns.CurrentTurn.currentPlayer && CanMovePiece(pieceId);

    public bool TrySelectWaitingPiece(int playerId, int pieceId)
    {
        if (!CanSelectWaitingPiece(playerId, pieceId)) return false;
        SelectPiece(playerId, pieceId, null);
        RefreshNavigation();
        return true;
    }

    private bool CanSelectPiece(int playerId, int pieceId)
    {
        if (!CanAcceptInput || playerId != (int)turns.CurrentTurn.currentPlayer ||
            players == null || !players.TryGetPlayer(playerId, out var player) ||
            !player.TryGetPieceData(pieceId, out var piece) || piece.State != PieceState.InBoard) return false;
        return CanMovePiece(pieceId) || CharacterSkillRegistry.CanUseActive(playerId, pieceId);
    }

    private bool CanMovePiece(int pieceId)
    {
        if (turns == null || players == null || movement == null || turns.CurrentTurn == null ||
            turns.CurrentTurn.currentPhase != TurnPhase.WaitAction || turns.TryGetPendingForcedMove(out _) ||
            !players.TryGetPlayer((int)turns.CurrentTurn.currentPlayer, out var player) ||
            !player.TryGetPieceData(pieceId, out var piece) || !CcEffectService.CanMove(piece)) return false;
        foreach (var result in turns.PendingResults)
        {
            int count = PreviewMoveCount(piece, result);
            if (count == 0 || (piece.State == PieceState.Waiting && count < 0)) continue;
            if (movement.TryPreviewLanding(player.PlayerId, pieceId, count, out _, out _)) return true;
        }
        return false;
    }

    private int PreviewMoveCount(PlayerRuntimeData.PieceRuntimeData piece, YutThrowData result)
    {
        int count = YutResultRule.GetMoveCount(result.result);
        if (CharacterSkillRegistry.AreSkillsEnabled &&
            CharacterSkillRegistry.TryGet((int)turns.CurrentTurn.currentPlayer, piece.PieceId, out var status))
            return status.PreviewMoveCount(count, result);
        var scale = piece.Cc.Get(CcDefine.Move_scale);
        return scale != null ? count * scale.Value : count;
    }

    private bool IsSkillCandidate(DebugPieceView view)
    {
        if (view == null || activeButton == null) return false;
        var piece = CcEffectService.GetPiece(view.PlayerId, view.PieceId);
        if (piece != CcEffectService.StackLeader(piece)) return false;
        if (activeButton.IsSelectingTarget)
            return CharacterSkillRegistry.TryGet((int)turns.CurrentTurn.currentPlayer,
                activeButton.CurrentCasterPieceId, out var caster) &&
                caster.CanSelectActiveTarget(view.PlayerId, view.PieceId);
        return view.PlayerId == (int)turns.CurrentTurn.currentPlayer &&
            CharacterSkillRegistry.CanUseActive(view.PlayerId, view.PieceId);
    }

    private void SelectPiece(int playerId, int pieceId, DebugPieceView view)
    {
        ClearPieceSelection();
        selectedPlayerId = playerId;
        selectedPieceId = pieceId;
        selectedView = view;
        if (selectedView != null) selectedView.SetSelected(true);
        activeButton?.SetCasterPiece(pieceId);
    }

    private void ClearPieceSelection()
    {
        if (selectedView != null) selectedView.SetSelected(false);
        selectedView = null;
        selectedPieceId = -1;
        selectedPlayerId = -1;
    }

    private void HandlePendingResultsChanged(List<YutThrowData> results)
    {
        // 대기 말은 보드 마커가 바뀌지 않아도 남은 윷 결과에 따라 선택 가능 여부가 달라진다.
        renderedState = null;
        ClearPieceSelection();
        if (!SkillSelectionActive) activeButton?.ClearCasterPiece();
        RefreshNavigation();
    }

    private void HandlePhaseChanged(TurnContext context)
    {
        if (context == null || (selectedPlayerId > 0 && selectedPlayerId != (int)context.currentPlayer))
            ClearPieceSelection();
        RefreshNavigation();
    }

    private void HandleTurnEnded(PlayerSlot player)
    {
        ResetFocus();
        ClearPieceSelection();
        renderedState = null;
        if (navigation != null) navigation.ClearAll();
    }

    private void HandleSkillCompleted(CharacterActiveResult result)
    {
        if (result.Succeeded) ClearPieceSelection();
        RefreshNavigation();
    }

    public void RefreshNavigation()
    {
        if (refreshing || navigation == null) return;
        refreshing = true;
        try
        {
            var hints = new List<MoveDestinationSelector.PieceHint>();
            var destinations = new List<MoveDestinationSelector.DestinationHint>();
            var key = new StringBuilder();
            if (CanAcceptInput)
            {
                int ownerId = (int)turns.CurrentTurn.currentPlayer;
                key.Append(ownerId).Append('/').Append(turns.CurrentTurn.currentPhase)
                    .Append('/').Append(selectedPieceId).Append('/').Append(SkillSelectionActive)
                    .Append('/').Append(activeButton != null && activeButton.IsSelectingTarget);
                var views = FindObjectsByType<DebugPieceView>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                Array.Sort(views, (a, b) => a.GetInstanceID().CompareTo(b.GetInstanceID()));
                foreach (var pieceView in views)
                {
                    bool isSkill = SkillSelectionActive ? IsSkillCandidate(pieceView) :
                        pieceView.PlayerId == ownerId && CanSelectPiece(ownerId, pieceView.PieceId) &&
                        CharacterSkillRegistry.CanUseActive(ownerId, pieceView.PieceId);
                    bool isMove = !SkillSelectionActive && pieceView.PlayerId == ownerId &&
                        CanSelectPiece(ownerId, pieceView.PieceId) && CanMovePiece(pieceView.PieceId);
                    if (!isSkill && !isMove) continue;
                    hints.Add(new MoveDestinationSelector.PieceHint(pieceView, isSkill));
                    key.Append('|').Append(pieceView.GetInstanceID()).Append(':').Append(isSkill).Append(':').Append(isMove);
                }
                if (!SkillSelectionActive && selectedPieceId >= 0 && CanMovePiece(selectedPieceId) &&
                    players.TryGetPlayer(ownerId, out var owner) && owner.TryGetPieceData(selectedPieceId, out var selected))
                {
                    var seen = new HashSet<YutResult>();
                    var results = new List<YutThrowData>(turns.PendingResults);
                    results.Sort((a, b) => YutResultRule.GetMoveCount(a.result).CompareTo(YutResultRule.GetMoveCount(b.result)));
                    foreach (var result in results)
                    {
                        if (!seen.Add(result.result)) continue;
                        int count = PreviewMoveCount(selected, result);
                        if (count == 0 || (selected.State == PieceState.Waiting && count < 0) ||
                            !movement.TryPreviewLanding(ownerId, selectedPieceId, count, out var tile, out bool finished)) continue;
                        destinations.Add(new MoveDestinationSelector.DestinationHint(selectedPieceId, result.result, tile, finished));
                        key.Append('>').Append(result.result).Append(':').Append(tile).Append(':').Append(finished);
                    }
                }
            }
            string state = key.ToString();
            if (state == renderedState) return;
            renderedState = state;
            ResetFocus();
            waiting.Clear();
            board.Clear();
            if (CanAcceptInput)
            {
                int owner = (int)turns.CurrentTurn.currentPlayer;
                if (!SkillSelectionActive && players != null && players.TryGetPlayer(owner, out var player))
                    foreach (var piece in player.RuntimeData.Pieces)
                        if (CanSelectWaitingPiece(owner, piece.PieceId)) waiting.Add(piece.PieceId);
                foreach (var hint in hints)
                    if (SkillSelectionActive || CanMovePiece(hint.View.PieceId)) board.Add(hint.View);
            }
            navigation.ShowNavigation(hints, destinations);
        }
        finally { refreshing = false; }
    }

    private static bool TryFindPiece(Camera camera, Vector2 position,
        Func<DebugPieceView, bool> eligible, out DebugPieceView selected)
    {
        selected = null;
        Ray ray = camera.ScreenPointToRay(position);
        float nearest = float.PositiveInfinity;
        foreach (var view in FindObjectsByType<DebugPieceView>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (!eligible(view)) continue;
            foreach (var collider in view.GetComponentsInChildren<Collider>(false))
            {
                if (!collider.enabled || !collider.Raycast(ray, out var hit, camera.farClipPlane) || hit.distance >= nearest) continue;
                nearest = hit.distance;
                selected = view;
            }
        }
        if (selected == null && DebugPieceView.TryFindAtScreenPosition(camera, position, out var fallback) && eligible(fallback))
            selected = fallback;
        return selected != null;
    }
}
