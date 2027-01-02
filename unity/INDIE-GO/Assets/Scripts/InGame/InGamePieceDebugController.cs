using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;
using YutArena.Common;
using YutArena.Managers;
using YutArena.Managers.GameProgress;

namespace YutArena.InGame
{
    /// <summary>Temporary visible board and piece selection layer for InGameScene.</summary>
    public sealed class InGamePieceDebugController : MonoBehaviour
    {
        [System.Serializable]
        private sealed class DebugBoardTilePosition
        {
            [SerializeField] private BoardTileId tileId;
            [SerializeField] private Vector3 position;

            public BoardTileId TileId => tileId;
            public Vector3 Position => position;

            public DebugBoardTilePosition(BoardTileId tileId, Vector3 position)
            {
                this.tileId = tileId;
                this.position = position;
            }
        }

        private static readonly Vector3[] DefaultHomePositions =
        {
            new Vector3(5.7f, -3.6f), new Vector3(5.7f, 3.6f),
            new Vector3(-5.7f, 3.6f), new Vector3(-5.7f, -3.6f)
        };
        private static readonly Vector3 BoardPiecePositionAdjustment = new Vector3(0f, 0.098f, -0.15f);
        private const float NormalMoveSecondsPerTile = 0.3f;

        private sealed class VisualMove
        {
            public readonly List<BoardTileId> Waypoints = new List<BoardTileId>();
            public Vector3 SegmentStart;
            public int NextWaypoint;
            public float Elapsed;
        }

        private sealed class PieceVisualRuntime
        {
            public GameObject Prefab;
            public CharacterStatusBehaviour Status;
            public GameObject Model;
            public GameObject Foothold;
            public bool IsVisible;
        }

        [Header("Piece Home Position Anchors")]
        [Tooltip("Player 1~4 말의 초기 대기 위치입니다. 빈 오브젝트를 씬에서 원하는 위치로 옮긴 뒤 순서대로 연결하세요.")]
        [SerializeField] private Transform[] playerHomeAnchors = new Transform[4];

        [Header("Piece Visual and Home Formation")]
        [Tooltip("생성되는 모든 말 프리팹의 기본 크기 배율입니다.")]
        [SerializeField, Min(0.01f)] private float pieceScaleMultiplier = 1f;

        [Header("Character Visual Transform")]
        [Tooltip("피스 기준 캐릭터 OBJ 루트의 로컬 위치입니다.")]
        [SerializeField] private Vector3 characterVisualLocalPosition = Vector3.zero;
        [Tooltip("카메라를 바라보는 기본 방향에 추가할 회전입니다.")]
        [SerializeField] private Vector3 characterVisualLocalRotation = new Vector3(-18f, 0f, 0f);
        [Tooltip("캐릭터별 외형 배율에 공통으로 적용할 크기입니다.")]
        [SerializeField] private Vector3 characterVisualLocalScale = Vector3.one * 1.7f;

        [Header("Foothold Visual Transform")]
        [Tooltip("피스 기준 발판 OBJ 루트의 로컬 위치입니다.")]
        [SerializeField] private Vector3 footholdVisualLocalPosition = new Vector3(0.024f, -0.004f, -0.1f);
        [SerializeField] private Vector3 footholdVisualLocalRotation = Vector3.zero;
        [SerializeField] private Vector3 footholdVisualLocalScale = Vector3.one * 1.5f;

        [Header("Carried Piece Storage")]
        [Tooltip("업힌 말 GameObject를 화면 밖에 모아둘 위치입니다.")]
        [SerializeField] private Transform carriedPieceStorageAnchor;
        [Tooltip("같은 플레이어의 업힌 말들이 서로 겹치지 않도록 PieceId별로 적용할 간격입니다.")]
        [SerializeField] private Vector3 carriedPieceSpacing = new Vector3(0.6f, 0f, 0f);
        [Tooltip("플레이어별 업힌 말 보관 위치 간격입니다.")]
        [SerializeField] private Vector3 carriedPlayerSpacing = new Vector3(0f, -1f, 0f);

        [Header("Board Tile Piece Formation")]
        [Tooltip("한 칸에 보이는 말이 1개일 때의 로컬 위치 오프셋입니다.")]
        [SerializeField] private Vector3[] onePieceTileOffsets =
        {
            Vector3.zero
        };
        [Tooltip("한 칸에 보이는 말이 2개일 때 각 말의 로컬 위치 오프셋입니다.")]
        [SerializeField] private Vector3[] twoPieceTileOffsets =
        {
            new Vector3(-0.25f, 0f, 0f),
            new Vector3(0.25f, 0f, 0f)
        };
        [Tooltip("한 칸에 보이는 말이 3개일 때 각 말의 로컬 위치 오프셋입니다.")]
        [SerializeField] private Vector3[] threePieceTileOffsets =
        {
            new Vector3(-0.28f, -0.2f, 0f),
            new Vector3(0.28f, -0.2f, 0f),
            new Vector3(0f, 0.25f, 0f)
        };
        [Tooltip("한 칸에 보이는 말이 4개일 때 각 말의 로컬 위치 오프셋입니다.")]
        [SerializeField] private Vector3[] fourPieceTileOffsets =
        {
            new Vector3(-0.25f, 0.25f, 0f),
            new Vector3(0.25f, 0.25f, 0f),
            new Vector3(-0.25f, -0.25f, 0f),
            new Vector3(0.25f, -0.25f, 0f)
        };

        [Header("Player 1 Home Formation")]
        [Tooltip("Player 1의 Piece 0~3 초기 배치 오프셋입니다.")]
        [FormerlySerializedAs("homePieceOffsets")]
        [SerializeField] private Vector3[] player1HomePieceOffsets = CreateDefaultHomePieceOffsets();

        [Header("Player 2 Home Formation")]
        [Tooltip("Player 2의 Piece 0~3 초기 배치 오프셋입니다.")]
        [SerializeField] private Vector3[] player2HomePieceOffsets = CreateDefaultHomePieceOffsets();

        [Header("Player 3 Home Formation")]
        [Tooltip("Player 3의 Piece 0~3 초기 배치 오프셋입니다.")]
        [SerializeField] private Vector3[] player3HomePieceOffsets = CreateDefaultHomePieceOffsets();

        [Header("Player 4 Home Formation")]
        [Tooltip("Player 4의 Piece 0~3 초기 배치 오프셋입니다.")]
        [SerializeField] private Vector3[] player4HomePieceOffsets = CreateDefaultHomePieceOffsets();

        [Header("Debug Board Tile Positions")]
        [Tooltip("배경/타일 프리팹과 씬의 기본 말판이 모두 없을 때 생성되는 임시 원형 보드 좌표입니다.")]
        [SerializeField] private DebugBoardTilePosition[] debugBoardTilePositions = CreateDefaultDebugBoardTilePositions();

        private readonly Dictionary<BoardTileId, Vector3> boardPositions = new Dictionary<BoardTileId, Vector3>();
        private readonly Dictionary<BoardTileId, Transform> debugBoardTileAnchors = new Dictionary<BoardTileId, Transform>();
        private readonly Dictionary<BoardTileId, List<DebugPieceView>> visiblePieceViewsByTile = new Dictionary<BoardTileId, List<DebugPieceView>>();
        private readonly Dictionary<DebugPieceView, Vector3> tileFormationOffsets = new Dictionary<DebugPieceView, Vector3>();
        private readonly List<DebugPieceView> pieceViews = new List<DebugPieceView>();
        private readonly Dictionary<DebugPieceView, PieceVisualRuntime> pieceVisuals =
            new Dictionary<DebugPieceView, PieceVisualRuntime>();
        private readonly Dictionary<DebugPieceView, VisualMove> visualMoves = new Dictionary<DebugPieceView, VisualMove>();
        private readonly List<YutThrowData> pendingResults = new List<YutThrowData>();
        private PlayerManager playerManager;
        private TestTurnManager turnManager;
        private MapManager mapManager;
        private PieceMovementManager pieceMovementManager;
        private FixedFootholdCatalog footholdCatalog;
        private bool visualTransformsDirty;

        private void Start() => StartCoroutine(InitializeAfterGameStarts());

        private void OnValidate() => visualTransformsDirty = true;

        private IEnumerator InitializeAfterGameStarts()
        {
            yield return null;
            playerManager = FindFirstObjectByType<PlayerManager>();
            turnManager = FindFirstObjectByType<TestTurnManager>();
            mapManager = FindFirstObjectByType<MapManager>();
            pieceMovementManager = FindFirstObjectByType<PieceMovementManager>();
            footholdCatalog = Resources.Load<FixedFootholdCatalog>(FixedFootholdCatalog.ResourcePath);
            if (playerManager == null || turnManager == null)
            {
                Debug.LogError("InGamePieceDebugController requires PlayerManager and TestTurnManager.", this);
                yield break;
            }
            if (footholdCatalog == null)
                Debug.LogError("FixedFootholdCatalog resource is missing. The existing 2D foothold will be used.", this);

            // 실제 보드 프리팹이 없을 때만 공통 Anchor 위에 원형 디버그 마커를 표시한다.
            if (mapManager == null || !mapManager.HasMapVisual)
                BuildBoard();
            InitializePieceRuntimes();

            turnManager.OnPendingResultsChanged += HandlePendingResultsChanged;
            if (pieceMovementManager != null)
                pieceMovementManager.OnVisualMoveResolved += HandleVisualMoveResolved;
        }

        private void InitializePieceRuntimes()
        {
            // Awake가 외형을 생성하기 전에 수명 관리를 설정하기 위한 임시 빈 부모입니다.
            var setupRoot = new GameObject("PieceRuntimeSetup");
            setupRoot.transform.SetParent(transform, false);
            setupRoot.SetActive(false);
            try
            {
                foreach (PlayerController player in playerManager.ActivePlayers)
                foreach (PlayerRuntimeData.PieceRuntimeData piece in player.RuntimeData.Pieces)
                {
                    if (player.JobPiecePrefab == null)
                    {
                        Debug.LogError($"{player.name} has no Job Piece Prefab assigned.", player);
                        break;
                    }
    
                    CharacterStatusBehaviour template = player.JobPiecePrefab.GetComponent<CharacterStatusBehaviour>();
                    GameObject pieceObject;
                    CharacterStatusBehaviour status = null;
                    if (template != null)
                    {
                        // 현재 캐릭터 프리팹은 스킬 컴포넌트만 갖고, 모델은 CharacterData에서 가져옵니다.
                        pieceObject = Instantiate(player.JobPiecePrefab, setupRoot.transform);
                        status = pieceObject.GetComponent<CharacterStatusBehaviour>();
                        status.ManageBoardVisualLifetime(piece.PieceId);
                        pieceObject.transform.SetParent(player.transform, false);
                    }
                    else
                    {
                        // 모델 자체가 지정된 디버그 프리팹도 출루 전에는 복제하지 않습니다.
                        pieceObject = new GameObject("PieceRuntime");
                        pieceObject.transform.SetParent(player.transform, false);
                    }
                    DebugPieceView view = pieceObject.GetComponent<DebugPieceView>();
                    if (view == null)
                        view = pieceObject.AddComponent<DebugPieceView>();
                    view.Configure(player.PlayerId, piece.PieceId);
                    view.SetBaseScaleMultiplier(pieceScaleMultiplier);
                    pieceObject.name = $"PieceRuntime_P{player.PlayerId}_{piece.PieceId + 1}";
                    pieceViews.Add(view);
                    pieceVisuals.Add(view, new PieceVisualRuntime { Prefab = player.JobPiecePrefab, Status = status });
                    if (piece.State == PieceState.InBoard && !IsCarriedPiece(piece))
                        EnsurePieceVisual(view, piece, false);
                }
            }
            finally { CharacterStatusBehaviour.ReleaseBoardVisual(setupRoot); }
        }

        private GameObject AttachFixedFoothold(DebugPieceView view, Transform pieceTransform, int playerId)
        {
            GameObject footholdPrefab = footholdCatalog != null
                ? footholdCatalog.GetForPlayer(playerId)
                : null;
            if (footholdPrefab == null)
                return null;

            GameObject foothold = Instantiate(footholdPrefab, pieceTransform);
            foothold.name = $"P{playerId}_{footholdPrefab.name}";
            view.AttachFoothold(foothold);
            return foothold;
        }

        private Quaternion GetCharacterVisualRotation(Transform pieceTransform, Camera camera)
        {
            Vector3 direction = Vector3.back;
            if (camera != null)
                direction = camera.orthographic ? -camera.transform.forward : camera.transform.position - pieceTransform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f) direction = Vector3.back;

            Quaternion worldRotation = Quaternion.LookRotation(direction, Vector3.up) * Quaternion.Euler(characterVisualLocalRotation);
            return Quaternion.Inverse(pieceTransform.rotation) * worldRotation;
        }

        private void ApplyPieceVisualTransforms(PieceVisualRuntime visual, Transform pieceTransform, Camera camera)
        {
            Quaternion characterRotation = GetCharacterVisualRotation(pieceTransform, camera);
            Vector3 characterScale = characterVisualLocalScale;
            if (visual.Status != null && visual.Status.Data != null)
                characterScale *= Mathf.Max(0.01f, visual.Status.Data.boardVisualScaleMultiplier);

            if (visual.Status != null)
                visual.Status.SetBoardVisualTransform(characterVisualLocalPosition, characterRotation, characterScale);
            else if (visual.Model != null)
            {
                visual.Model.transform.SetLocalPositionAndRotation(characterVisualLocalPosition, characterRotation);
                visual.Model.transform.localScale = characterScale;
            }

            if (visual.Foothold != null)
            {
                visual.Foothold.transform.SetLocalPositionAndRotation(
                    footholdVisualLocalPosition, Quaternion.Euler(footholdVisualLocalRotation));
                visual.Foothold.transform.localScale = footholdVisualLocalScale;
            }
        }

        private void EnsurePieceVisual(DebugPieceView view, PlayerRuntimeData.PieceRuntimeData piece, bool enteringAtStart)
        {
            if (!pieceVisuals.TryGetValue(view, out var visual) || visual.IsVisible) return;
            BoardTileId tile = enteringAtStart || piece.CurrentTileId == BoardTileId.None
                ? BoardTileId.Start : piece.CurrentTileId;
            if (!TryGetTileWorldPosition(tile, out Vector3 position)) return;
            // 모델의 Awake/OnEnable 이전에 Start에 배치하여 외곽에서 날아오는 프레임을 없앱니다.
            view.transform.position = position;
            if (TryGetHomeAnchor(view.PlayerId, out Transform home)) view.transform.rotation = home.rotation;
            if (visual.Status != null)
                visual.Status.SetBoardVisualActive(true);
            else
            {
                visual.Model = Instantiate(visual.Prefab, view.transform);
                DebugPieceView.EnsureSelectionCollider(visual.Model);
            }
            visual.Foothold = AttachFixedFoothold(view, view.transform, view.PlayerId);
            ApplyPieceVisualTransforms(visual, view.transform, Camera.main);
            visual.IsVisible = true;
            view.gameObject.name = $"Piece_P{view.PlayerId}_{view.PieceId + 1}";
            if (visual.Status != null && piece.Cc.Has(CcDefine.Stack_fake) &&
                playerManager.TryGetPlayer(view.PlayerId, out var owner))
                CcBoardEffects.RefreshClones(owner, piece);
        }

        private void RemovePieceVisual(DebugPieceView view)
        {
            if (!pieceVisuals.TryGetValue(view, out var visual)) return;
            if (!visual.IsVisible)
            {
                visualMoves.Remove(view);
                return;
            }
            if (visual.Status != null) visual.Status.SetBoardVisualActive(false);
            CharacterStatusBehaviour.ReleaseBoardVisual(visual.Model);
            CharacterStatusBehaviour.ReleaseBoardVisual(visual.Foothold);
            if (view.TryGetComponent<CcCloneView>(out var clones)) clones.ClearVisuals();
            visual.Model = null;
            visual.Foothold = null;
            visual.IsVisible = false;
            visualMoves.Remove(view);
            // 외형 없는 스킬 처리 루트만 남깁니다. 화면 밖에 3D 말을 보관하지 않습니다.
            view.transform.localPosition = Vector3.zero;
            view.gameObject.name = $"PieceRuntime_P{view.PlayerId}_{view.PieceId + 1}";
        }

        private void Update()
        {
            if (YutArena.UI.SettingsPanel.IsBlockingInput) { RefreshPiecePositions(); return; }
            if (playerManager == null || turnManager == null) return;
            LocalSelectionInput.Poll(playerManager.ActivePlayers.Count);
            if (!LocalSelectionInput.SharedInputAvailable)
            {
                RefreshPiecePositions();
                return;
            }
            // 입력 장치는 "차례인 사람" 기준으로 고른다.
            // (2인 1조는 currentPlayer가 팀 캐릭터 번호라, 그대로 쓰면 3P 차례에 1P 패드가 던지게 된다)
            PlayerSlot turnPerson = turnManager.CurrentPerson != PlayerSlot.None
                ? turnManager.CurrentPerson
                : turnManager.CurrentTurn.currentPlayer;
            int playerIndex = (int)turnPerson - 1;
            bool keyboardTurn = LocalSelectionInput.UsesKeyboard(playerIndex);
            Gamepad turnPad = LocalSelectionInput.GetInputGamepad(playerIndex);
            if (((keyboardTurn && GameInput.Pressed(GameAction.Throw)) ||
                 (turnPad != null && !LocalSelectionInput.JoinedThisFrame(playerIndex) &&
                  GameInput.Pressed(GameAction.Throw, turnPad))) &&
                turnManager.CurrentTurn.currentPhase == TurnPhase.WaitThrow)
                turnManager.RequestThrow();

            // 이동 선택(WaitAction) 중에는 MoveDestinationSelector 가 클릭을 소유한다.
            // 그 외 단계에서는 종전과 동일하게 이 컨트롤러가 말 클릭을 처리한다.
            if (keyboardTurn && Mouse.current != null && GameInput.Pressed(GameAction.SelectPiece) &&
                turnManager.CurrentTurn.currentPhase != TurnPhase.WaitAction)
                TrySelectPieceAtPointer();
            RefreshPiecePositions();
        }

        private void OnDestroy()
        {
            if (turnManager != null) turnManager.OnPendingResultsChanged -= HandlePendingResultsChanged;
            if (pieceMovementManager != null)
                pieceMovementManager.OnVisualMoveResolved -= HandleVisualMoveResolved;
        }

        // [수정] WaitAction 단계의 말 클릭 → 목적지 선택은 MoveDestinationSelector 가 담당한다.
        // 이 핸들러는 WaitAction 이 아닌 단계에서만 도달하며(Update 의 단계 가드), 현재는 no-op 이다.
        private void HandlePieceClicked(DebugPieceView view)
        {
            if (turnManager.CurrentTurn.currentPhase != TurnPhase.WaitAction ||
                view.PlayerId != (int)turnManager.CurrentTurn.currentPlayer || pendingResults.Count == 0) return;

            // 이동 선택 흐름은 MoveDestinationSelector 로 이관됨.
        }

        private void TrySelectPieceAtPointer()
        {
            Camera mainCamera = Camera.main;
            if (mainCamera == null) return;

            Vector2 screenPosition = GameInput.PointerPosition;
            if (DebugPieceView.TryFindAtScreenPosition(mainCamera, screenPosition, out DebugPieceView view))
                HandlePieceClicked(view);
        }

        private void HandlePendingResultsChanged(List<YutThrowData> results)
        {
            pendingResults.Clear();
            pendingResults.AddRange(results);
        }

        private void HandleVisualMoveResolved(
            int playerId,
            IReadOnlyList<int> pieceIds,
            IReadOnlyList<BoardTileId> path)
        {
            foreach (DebugPieceView view in pieceViews)
            {
                if (view == null || view.PlayerId != playerId || !pieceIds.Contains(view.PieceId)) continue;
                if (!playerManager.TryGetPlayer(playerId, out PlayerController player) ||
                    !player.TryGetPieceData(view.PieceId, out PlayerRuntimeData.PieceRuntimeData piece)) continue;
                if (piece.State != PieceState.InBoard || IsCarriedPiece(piece))
                {
                    RemovePieceVisual(view);
                    continue;
                }
                EnsurePieceVisual(view, piece, true);

                if (!visualMoves.TryGetValue(view, out VisualMove move))
                {
                    move = new VisualMove { SegmentStart = view.transform.position };
                    visualMoves.Add(view, move);
                }

                foreach (BoardTileId tile in path)
                {
                    BoardTileId visualTile = tile == BoardTileId.None ? BoardTileId.Start : tile;
                    if (TryGetTileWorldPosition(visualTile, out _))
                        move.Waypoints.Add(visualTile);
                }
            }
        }

        private void BuildBoard()
        {
            boardPositions.Clear();
            debugBoardTileAnchors.Clear();

            if (debugBoardTilePositions == null || debugBoardTilePositions.Length == 0)
                debugBoardTilePositions = CreateDefaultDebugBoardTilePositions();

            foreach (DebugBoardTilePosition entry in debugBoardTilePositions)
            {
                if (entry == null || entry.TileId == BoardTileId.None || entry.TileId == BoardTileId.Goal ||
                    entry.TileId == BoardTileId.Corner04)
                    continue;

                if (debugBoardTileAnchors.ContainsKey(entry.TileId))
                {
                    Debug.LogWarning($"Duplicate debug board tile position: {entry.TileId}", this);
                    continue;
                }

                var marker = new GameObject(entry.TileId.ToString());
                if (mapManager != null && mapManager.TryGetTileAnchor(entry.TileId, out Transform commonTileAnchor))
                {
                    marker.transform.SetParent(commonTileAnchor, false);
                    marker.transform.localPosition = Vector3.zero;
                }
                else
                {
                    marker.transform.SetParent(transform);
                    marker.transform.position = entry.Position;
                }
                marker.transform.localScale = Vector3.one * 0.62f;
                var renderer = marker.AddComponent<SpriteRenderer>();
                renderer.sprite = CreateCircleSprite();
                renderer.color = entry.TileId == BoardTileId.Start ? new Color(0.8f, 0.9f, 1f) : new Color(0.85f, 0.85f, 0.85f);
                renderer.sortingOrder = 1;

                boardPositions.Add(entry.TileId, marker.transform.position);
                debugBoardTileAnchors.Add(entry.TileId, marker.transform);
            }
        }

        private void RefreshPiecePositions()
        {
            foreach (DebugPieceView view in pieceViews)
            {
                if (view == null || !playerManager.TryGetPlayer(view.PlayerId, out var owner) ||
                    !owner.TryGetPieceData(view.PieceId, out var piece)) continue;
                if (piece.State != PieceState.InBoard || IsCarriedPiece(piece)) RemovePieceVisual(view);
                else EnsurePieceVisual(view, piece, false);
            }

            Camera camera = Camera.main;
            if (visualTransformsDirty)
            {
                foreach (var pair in pieceVisuals)
                    if (pair.Key != null && pair.Value.IsVisible)
                        ApplyPieceVisualTransforms(pair.Value, pair.Key.transform, camera);
                visualTransformsDirty = false;
            }
            BuildTileFormationOffsets();

            foreach (DebugPieceView view in pieceViews)
            {
                if (!playerManager.TryGetPlayer(view.PlayerId, out PlayerController player) ||
                    !player.TryGetPieceData(view.PieceId, out PlayerRuntimeData.PieceRuntimeData piece)) continue;
                if (piece.State != PieceState.InBoard || IsCarriedPiece(piece) ||
                    !pieceVisuals.TryGetValue(view, out var visual) || !visual.IsVisible) continue;
                Vector3 formationOffset = tileFormationOffsets.TryGetValue(view, out Vector3 offset)
                    ? offset
                    : Vector3.zero;
                Vector3 target = GetDisplayPosition(piece, view.PlayerId, view.PieceId) + formationOffset;
                if (visualMoves.TryGetValue(view, out VisualMove move))
                    AdvanceVisualMove(view, move, target);
                else
                {
                    visualMoves.Remove(view);
                    view.transform.position = target;
                }
                if (TryGetHomeAnchor(view.PlayerId, out Transform homeAnchor))
                    view.transform.rotation = homeAnchor.rotation;
                Quaternion characterRotation = GetCharacterVisualRotation(view.transform, camera);
                if (visual.Status != null)
                    visual.Status.SetBoardVisualRotation(characterRotation);
                else if (visual.Model != null)
                    visual.Model.transform.localRotation = characterRotation;
                bool canSelect = turnManager.CurrentTurn.currentPhase == TurnPhase.WaitAction &&
                                 view.PlayerId == (int)turnManager.CurrentTurn.currentPlayer;
                view.SetSelected(canSelect);
            }
        }

        private void AdvanceVisualMove(DebugPieceView view, VisualMove move, Vector3 finalTarget)
        {
            float remaining = Time.deltaTime * GeneralSettingsManager.PresentationSpeedMultiplier;
            while (remaining > 0f && move.NextWaypoint < move.Waypoints.Count)
            {
                float slice = Mathf.Min(remaining, NormalMoveSecondsPerTile - move.Elapsed);
                remaining -= slice;
                move.Elapsed += slice;
                // 고정 좌표 대신 현재 Anchor를 조회하여 이동 중 칸 위치 변경도 반영합니다.
                bool isFinalWaypoint = move.NextWaypoint == move.Waypoints.Count - 1;
                Vector3 waypoint = finalTarget;
                if (!isFinalWaypoint && !TryGetTileWorldPosition(move.Waypoints[move.NextWaypoint], out waypoint))
                    waypoint = finalTarget;
                view.transform.position = Vector3.Lerp(
                    move.SegmentStart, waypoint, Mathf.Clamp01(move.Elapsed / NormalMoveSecondsPerTile));
                if (move.Elapsed < NormalMoveSecondsPerTile) break;
                move.SegmentStart = waypoint;
                move.NextWaypoint++;
                move.Elapsed = 0f;
            }

            if (move.NextWaypoint < move.Waypoints.Count) return;
            visualMoves.Remove(view);
            view.transform.position = finalTarget;
        }

        private void BuildTileFormationOffsets()
        {
            tileFormationOffsets.Clear();
            foreach (List<DebugPieceView> tileViews in visiblePieceViewsByTile.Values)
                tileViews.Clear();

            foreach (DebugPieceView view in pieceViews)
            {
                if (!playerManager.TryGetPlayer(view.PlayerId, out PlayerController player) ||
                    !player.TryGetPieceData(view.PieceId, out PlayerRuntimeData.PieceRuntimeData piece) ||
                    piece.State != PieceState.InBoard ||
                    IsCarriedPiece(piece))
                {
                    continue;
                }

                BoardTileId tile = piece.CurrentTileId == BoardTileId.None
                    ? BoardTileId.Start
                    : piece.CurrentTileId;
                if (!visiblePieceViewsByTile.TryGetValue(tile, out List<DebugPieceView> tileViews))
                {
                    tileViews = new List<DebugPieceView>();
                    visiblePieceViewsByTile.Add(tile, tileViews);
                }

                tileViews.Add(view);
            }

            foreach (KeyValuePair<BoardTileId, List<DebugPieceView>> pair in visiblePieceViewsByTile)
            {
                List<DebugPieceView> tileViews = pair.Value;
                if (tileViews.Count == 0)
                    continue;

                tileViews.Sort(ComparePieceViews);
                for (int index = 0; index < tileViews.Count; index++)
                {
                    Vector3 localOffset = GetTileFormationOffset(tileViews.Count, index);
                    tileFormationOffsets[tileViews[index]] = RotateTileFormationOffset(pair.Key, localOffset);
                }
            }
        }

        private static int ComparePieceViews(DebugPieceView left, DebugPieceView right)
        {
            int playerComparison = left.PlayerId.CompareTo(right.PlayerId);
            return playerComparison != 0
                ? playerComparison
                : left.PieceId.CompareTo(right.PieceId);
        }

        private Vector3 GetTileFormationOffset(int pieceCount, int pieceIndex)
        {
            Vector3[] offsets;
            if (pieceCount <= 1)
                offsets = onePieceTileOffsets;
            else if (pieceCount == 2)
                offsets = twoPieceTileOffsets;
            else if (pieceCount == 3)
                offsets = threePieceTileOffsets;
            else
                offsets = fourPieceTileOffsets;

            if (offsets == null || offsets.Length == 0)
                return Vector3.zero;

            return offsets[Mathf.Clamp(pieceIndex, 0, offsets.Length - 1)];
        }

        private Vector3 RotateTileFormationOffset(BoardTileId tile, Vector3 localOffset)
        {
            if (mapManager != null && mapManager.TryGetTileAnchor(tile, out Transform mapAnchor))
                return mapAnchor.rotation * localOffset;

            if (debugBoardTileAnchors.TryGetValue(tile, out Transform debugAnchor))
                return debugAnchor.rotation * localOffset;

            return localOffset;
        }

        private static bool IsCarriedPiece(PlayerRuntimeData.PieceRuntimeData piece)
        {
            return piece.IsStacked && !piece.IsStackLeader;
        }

        /// <summary>
        /// 하이라이트 마커 배치용: BoardTileId 의 월드 좌표를 반환합니다.
        /// MapManager(실제 맵) → 디버그 원형 보드 앵커 → 좌표 캐시 순으로 조회하며,
        /// 실제 맵은 PieceAnchor, 기존 디버그 보드는 공통 높이/깊이 보정을 사용합니다.
        /// </summary>
        public bool TryGetTileWorldPosition(BoardTileId tile, out Vector3 position)
        {
            if (tile != BoardTileId.None && tile != BoardTileId.Goal)
            {
                if (mapManager != null && mapManager.TryGetPiecePosition(tile, out Vector3 mapTilePosition))
                {
                    position = mapTilePosition;
                    return true;
                }

                if (debugBoardTileAnchors.TryGetValue(tile, out Transform debugTileAnchor))
                {
                    position = debugTileAnchor.position + BoardPiecePositionAdjustment;
                    return true;
                }

                if (boardPositions.TryGetValue(tile, out Vector3 cachedPosition))
                {
                    position = cachedPosition + BoardPiecePositionAdjustment;
                    return true;
                }
            }

            position = Vector3.zero;
            return false;
        }

        /// <summary>
        /// 칸 윤곽선용: BoardTileId 에 해당하는 타일 "칸" Transform 을 반환합니다.
        /// 윤곽선을 이 자식으로 붙이면 칸의 위치/기울기(보드 평면)를 그대로 물려받는다.
        /// 실제 맵: 논리 Anchor(칸 원점, 보드 기울기) / 디버그 보드: 원형 마커.
        /// </summary>
        public bool TryGetTileTransform(BoardTileId tile, out Transform tileTransform)
        {
            tileTransform = null;
            if (tile == BoardTileId.None || tile == BoardTileId.Goal) return false;

            if (mapManager != null && mapManager.TryGetTileAnchor(tile, out Transform anchor) && anchor != null)
            {
                tileTransform = anchor;   // 칸 원점 + 보드 평면 기울기. 스케일 ≈ 1.
                return true;
            }

            if (debugBoardTileAnchors.TryGetValue(tile, out Transform debugAnchor) && debugAnchor != null)
            {
                tileTransform = debugAnchor;
                return true;
            }

            return false;
        }

        private Vector3 GetDisplayPosition(PlayerRuntimeData.PieceRuntimeData piece, int playerId, int pieceId)
        {
            if (piece.State != PieceState.InBoard || IsCarriedPiece(piece)) return Vector3.zero;
            BoardTileId tile = piece.CurrentTileId == BoardTileId.None ? BoardTileId.Start : piece.CurrentTileId;
            // 경유점/하이라이트와 동일한 중심점을 사용하고, 말별 분산 오프셋은 호출부에서 더합니다.
            return TryGetTileWorldPosition(tile, out Vector3 position) ? position : Vector3.zero;
        }

        private Vector3 GetCarriedPieceStoragePosition(int playerId, int pieceId)
        {
            // 씬 Anchor가 빠져도 업힌 말이 보드 위에 겹치지 않도록 확실한 화면 밖 좌표를 사용한다.
            Vector3 basePosition = carriedPieceStorageAnchor != null
                ? carriedPieceStorageAnchor.position
                : new Vector3(1000f, 1000f, 1000f);

            return basePosition +
                   carriedPlayerSpacing * Mathf.Max(0, playerId - 1) +
                   carriedPieceSpacing * Mathf.Max(0, pieceId);
        }

        private Vector3 GetHomePosition(int playerId, int pieceId)
        {
            int playerIndex = playerId - 1;
            if (TryGetHomeAnchor(playerId, out Transform homeAnchor))
                return homeAnchor.TransformPoint(GetHomePieceOffset(playerId, pieceId));

            // Anchor를 아직 연결하지 않은 기존 씬도 이전 대기 위치를 유지합니다.
            return DefaultHomePositions[playerIndex] + GetHomePieceOffset(playerId, pieceId);
        }

        private bool TryGetHomeAnchor(int playerId, out Transform homeAnchor)
        {
            int playerIndex = playerId - 1;
            if (playerHomeAnchors != null &&
                playerIndex >= 0 &&
                playerIndex < playerHomeAnchors.Length &&
                playerHomeAnchors[playerIndex] != null)
            {
                homeAnchor = playerHomeAnchors[playerIndex];
                return true;
            }

            homeAnchor = null;
            return false;
        }

        private Vector3 GetHomePieceOffset(int playerId, int pieceId)
        {
            Vector3[] offsets = playerId switch
            {
                1 => player1HomePieceOffsets,
                2 => player2HomePieceOffsets,
                3 => player3HomePieceOffsets,
                4 => player4HomePieceOffsets,
                _ => null
            };

            if (offsets != null && offsets.Length > 0)
                return offsets[pieceId % offsets.Length];

            return GetOffset(pieceId);
        }

        private static Vector3[] CreateDefaultHomePieceOffsets()
        {
            return new[]
            {
                new Vector3(-.58f, .58f, 0f), new Vector3(.58f, .58f, 0f),
                new Vector3(-.58f, -.58f, 0f), new Vector3(.58f, -.58f, 0f)
            };
        }

        private static DebugBoardTilePosition[] CreateDefaultDebugBoardTilePositions()
        {
            Dictionary<BoardTileId, Vector3> defaultLayout = CreateBoardLayout();
            var positions = new DebugBoardTilePosition[defaultLayout.Count];
            int index = 0;
            foreach (KeyValuePair<BoardTileId, Vector3> entry in defaultLayout)
            {
                positions[index++] = new DebugBoardTilePosition(entry.Key, entry.Value);
            }

            return positions;
        }

        private static Vector3 GetOffset(int pieceId)
        {
            Vector2[] offsets = { new Vector2(-.58f, .58f), new Vector2(.58f, .58f), new Vector2(-.58f, -.58f), new Vector2(.58f, -.58f) };
            return offsets[pieceId % offsets.Length];
        }

        private static Dictionary<BoardTileId, Vector3> CreateBoardLayout() => new Dictionary<BoardTileId, Vector3>
        {
            { BoardTileId.Start, new Vector3(4, -4) }, { BoardTileId.Outer01, new Vector3(4, -2.4f) }, { BoardTileId.Outer02, new Vector3(4, -.8f) }, { BoardTileId.Outer03, new Vector3(4, .8f) }, { BoardTileId.Outer04, new Vector3(4, 2.4f) }, { BoardTileId.Corner01, new Vector3(4, 4) },
            { BoardTileId.Outer05, new Vector3(2.4f, 4) }, { BoardTileId.Outer06, new Vector3(.8f, 4) }, { BoardTileId.Outer07, new Vector3(-.8f, 4) }, { BoardTileId.Outer08, new Vector3(-2.4f, 4) }, { BoardTileId.Corner02, new Vector3(-4, 4) },
            { BoardTileId.Outer09, new Vector3(-4, 2.4f) }, { BoardTileId.Outer10, new Vector3(-4, .8f) }, { BoardTileId.Outer11, new Vector3(-4, -.8f) }, { BoardTileId.Outer12, new Vector3(-4, -2.4f) }, { BoardTileId.Corner03, new Vector3(-4, -4) },
            { BoardTileId.Outer13, new Vector3(-2.4f, -4) }, { BoardTileId.Outer14, new Vector3(-.8f, -4) }, { BoardTileId.Outer15, new Vector3(.8f, -4) }, { BoardTileId.Outer16, new Vector3(2.4f, -4) },
            { BoardTileId.Inner01, new Vector3(2.65f, 2.65f) }, { BoardTileId.Inner02, new Vector3(1.3f, 1.3f) }, { BoardTileId.Center, Vector3.zero }, { BoardTileId.Inner03, new Vector3(-1.3f, -1.3f) }, { BoardTileId.Inner04, new Vector3(-2.65f, -2.65f) },
            { BoardTileId.Inner05, new Vector3(-2.65f, 2.65f) }, { BoardTileId.Inner06, new Vector3(-1.3f, 1.3f) }, { BoardTileId.Inner07, new Vector3(1.3f, -1.3f) }, { BoardTileId.Inner08, new Vector3(2.65f, -2.65f) }
        };

        private static Sprite CreateCircleSprite()
        {
            const int size = 32;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Vector2 center = new Vector2((size - 1) * .5f, (size - 1) * .5f);
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
                texture.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(size * .45f - Vector2.Distance(new Vector2(x, y), center) + 1)));
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f), size);
        }
    }
}
