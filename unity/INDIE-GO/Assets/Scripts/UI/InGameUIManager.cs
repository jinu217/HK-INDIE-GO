using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using YutArena.Common;
using YutArena.Managers;
using YutArena.InGame;
using YutArena.Online;
using YutArena.Test;

namespace YutArena.UI
{
    /// <summary>
    /// 인게임 HUD에 플레이어 정보, 턴 제한시간, 현재 턴 수를 표시합니다.
    /// Player Panels는 Player 1부터 순서대로 등록해야 합니다.
    /// </summary>
    public sealed class InGameUIManager : MonoBehaviour
    {

        [SerializeField] private InGameHUDTheme theme;

        [Header("Managers")]
        [SerializeField] private TestGameManager gameManager;
        [SerializeField] private TestTurnManager turnManager;
        [SerializeField] private PlayerManager playerManager;
        [SerializeField] private TestWinConditionManager winConditionManager;

        [Header("Player Panels (Player 1부터 순서대로)")]
        [SerializeField] private InGamePlayerPanelView[] playerPanels;

        [Header("Game Info")]
        [SerializeField] private GameObject turnCountRoot;
        [SerializeField] private TMP_Text turnTimeText;
        [Tooltip("현재 턴(라운드) 숫자")]
        [SerializeField] private TMP_Text turnCountText;
        [Tooltip("최대 턴 숫자. 제한이 없으면 0 표시")]
        [SerializeField] private TMP_Text maxTurnCountText;

        [Header("Current Player Skills")]
        [Tooltip("현재 턴 플레이어 캐릭터의 액티브 스킬 이미지")]
        [SerializeField] private Image activeSkillImage;
        [Tooltip("씬에 직접 만든 공용 액티브 스킬 버튼")]
        [SerializeField] private ActiveSkillButtonController activeSkillButtonController;
        [Tooltip("액티브 스킬 버튼에 붙인 Hover 트리거")]
        [SerializeField] private SkillTooltipTrigger activeSkillTooltip;

        [Header("Current Player SP")]
        [Tooltip("SP 이미지를 정렬할 HorizontalLayoutGroup 컨테이너")]
        [SerializeField] private RectTransform spContainer;
        [SerializeField] private Image spImageTemplate;
        [Header("Current Player Waiting Pieces")]
        [Tooltip("현재 턴 플레이어의 대기 말 이미지를 배치할 GridLayoutGroup 컨테이너")]
        [SerializeField] private RectTransform commonAvailablePiecesContainer;
        [Tooltip("대기 말 수만큼 복제할 버튼. 씬에서는 비활성화해 둡니다.")]
        [SerializeField] private Button commonAvailablePieceButtonTemplate;
        [Tooltip("대기 말 버튼을 눌렀을 때 목적지를 표시할 이동 선택기. 비우면 씬에서 찾습니다.")]
        [SerializeField] private MoveDestinationSelector moveDestinationSelector;

        private readonly List<Image> spImages = new List<Image>();
        private readonly List<Button> commonPieceButtons = new List<Button>();
        private readonly List<int> waitingPieceIds = new List<int>();
        private int waitingPlayerId;
        private Button onlineThrowButton;
        private YutThrowManager onlineThrowPresentation;

        private void Awake()
        {
            if (gameManager == null) gameManager = TestGameManager.Instance;
            if (gameManager == null) gameManager = FindFirstObjectByType<TestGameManager>();
            if (turnManager == null) turnManager = FindFirstObjectByType<TestTurnManager>();
            if (playerManager == null) playerManager = FindFirstObjectByType<PlayerManager>();
            if (winConditionManager == null) winConditionManager = FindFirstObjectByType<TestWinConditionManager>();
            if (moveDestinationSelector == null) moveDestinationSelector = FindFirstObjectByType<MoveDestinationSelector>();
            if (OnlineMatchSession.Current != null)
            {
                onlineThrowPresentation = FindFirstObjectByType<YutThrowManager>();
                foreach (Button button in FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
                        if (button.onClick.GetPersistentTarget(i) == turnManager &&
                            button.onClick.GetPersistentMethodName(i) == nameof(TestTurnManager.TestRequestThrow))
                            onlineThrowButton = button;
                }
            }
        }

        private void LateUpdate()
        {
            if (onlineThrowButton != null)
                onlineThrowButton.interactable = OnlineMatchSession.Current?.CanLocalThrow == true &&
                    (onlineThrowPresentation == null || !onlineThrowPresentation.IsThrowing);
        }

        private void OnEnable()
        {
            CharacterSkillRegistry.SkillPointChanged += HandleSkillPointChanged;
            if (turnManager != null)
            {
                turnManager.OnTurnStarted += HandleTurnStarted;
                turnManager.OnTurnPhaseChanged += HandleTurnPhaseChanged;
            }

            RefreshAll();
        }

        private void OnDisable()
        {
            CharacterSkillRegistry.SkillPointChanged -= HandleSkillPointChanged;
            foreach (Image image in spImages)
                if (image != null) image.gameObject.SetActive(false);
            if (turnManager != null)
            {
                turnManager.OnTurnStarted -= HandleTurnStarted;
                turnManager.OnTurnPhaseChanged -= HandleTurnPhaseChanged;
            }
        }

        private void Update()
        {
            RefreshTimers();
            RefreshVictoryConditions();
            RefreshCommonAvailablePieces();
        }

        public void RefreshAll()
        {
            RefreshPlayerPanels();
            RefreshTurnInfo();
            RefreshTimers();
            RefreshCurrentPlayerSkills();
            RefreshCurrentPlayerSP();
            RefreshCommonAvailablePieces();
        }

        private void HandleTurnStarted(PlayerSlot player)
        {
            // PlayerManager.SetupPlayers 직후 첫 턴 이벤트가 오므로 이 시점에
            // 캐릭터 선택 결과까지 포함해 패널 전체를 다시 채웁니다.
            RefreshPlayerPanels();
            RefreshTurnHighlights(OnlineMatchSession.Current != null ? turnManager.CurrentPerson : player);
            RefreshTurnInfo();
            RefreshCurrentPlayerSkills(player);
            RefreshCurrentPlayerSP();
            RefreshCommonAvailablePieces();
            if (OnlineMatchSession.Current is OnlineMatchSession match)
            {
                int actor = (int)turnManager.CurrentPerson;
                if (actor > 0 && actor <= match.Names.Length)
                {
                    var chat = FindFirstObjectByType<InGameChatController>();
                    if (chat != null) chat.AddSystemMessage(actor == match.LocalSlot
                        ? "내 차례입니다." : $"{actor}P {match.Names[actor - 1]}의 차례입니다.");
                }
            }
        }

        private void RefreshCommonAvailablePieces()
        {
            if (commonAvailablePiecesContainer == null || commonAvailablePieceButtonTemplate == null) return;
            commonAvailablePieceButtonTemplate.gameObject.SetActive(false);

            waitingPieceIds.Clear();
            Sprite pieceSprite = null;
            int playerId = turnManager != null && turnManager.CurrentTurn != null
                ? (int)turnManager.CurrentTurn.currentPlayer : 0;
            if (OnlineMatchSession.Current?.CanLocalAct == false) playerId = 0;
            waitingPlayerId = playerId;
            if (playerId > 0 && playerManager != null &&
                playerManager.TryGetPlayer(playerId, out PlayerController player) &&
                player.RuntimeData != null)
            {
                foreach (PlayerRuntimeData.PieceRuntimeData piece in player.RuntimeData.Pieces)
                    if (piece.State == PieceState.Waiting) waitingPieceIds.Add(piece.PieceId);
                pieceSprite = player.SelectedCharacter != null
                    ? player.SelectedCharacter.pieceImage : null;
            }

            while (commonPieceButtons.Count < waitingPieceIds.Count)
            {
                int index = commonPieceButtons.Count;
                Button button = Instantiate(commonAvailablePieceButtonTemplate,
                    commonAvailablePiecesContainer, false);
                button.name = $"Piece{index + 1}Button";
                button.onClick.AddListener(() => HandleWaitingPieceClicked(index));
                commonPieceButtons.Add(button);
            }

            while (commonPieceButtons.Count > waitingPieceIds.Count)
            {
                int last = commonPieceButtons.Count - 1;
                Button button = commonPieceButtons[last];
                commonPieceButtons.RemoveAt(last);
                if (button == null) continue;
                button.gameObject.SetActive(false);
                Destroy(button.gameObject);
            }

            for (int i = 0; i < commonPieceButtons.Count; i++)
            {
                Button button = commonPieceButtons[i];
                if (button == null) continue;
                int pieceId = waitingPieceIds[i];
                button.name = $"Piece{pieceId + 1}Button";
                button.interactable = moveDestinationSelector != null &&
                    moveDestinationSelector.CanSelectWaitingPiece(playerId, pieceId);
                Image image = button.targetGraphic as Image;
                if (image == null) continue;
                image.sprite = pieceSprite;
                image.enabled = pieceSprite != null;
                button.gameObject.SetActive(true);
            }
        }

        private void HandleWaitingPieceClicked(int buttonIndex)
        {
            if (moveDestinationSelector == null ||
                buttonIndex < 0 || buttonIndex >= waitingPieceIds.Count)
                return;

            moveDestinationSelector.TrySelectWaitingPiece(waitingPlayerId, waitingPieceIds[buttonIndex]);
        }

        private void HandleTurnPhaseChanged(TurnContext turn)
        {
            RefreshTurnInfo();
        }

        private void HandleSkillPointChanged(SkillPointChange change)
        {
            if (turnManager != null && turnManager.CurrentTurn != null &&
                change.PlayerId == (int)turnManager.CurrentTurn.currentPlayer)
                RefreshCurrentPlayerSP();
        }

        private void RefreshCurrentPlayerSP()
        {
            if (spContainer == null || theme == null || theme.skillPointFilled == null || spImageTemplate == null)
            {
                foreach (Image image in spImages)
                    if (image != null) image.gameObject.SetActive(false);
                return;
            }
            int playerId = turnManager != null && turnManager.CurrentTurn != null
                ? (int)turnManager.CurrentTurn.currentPlayer : 0;
            int count = CharacterSkillRegistry.GetSkillPoints(playerId);
            int maximum = CharacterSkillRegistry.GetMaxSkillPoints(playerId);
            RefreshSPImages(count, maximum);
        }

        private void RefreshSPImages(int count, int maximum)
        {
            maximum = Mathf.Max(0, maximum);
            count = Mathf.Clamp(count, 0, maximum);
            while (spImages.Count < maximum)
            {
                Image image = Instantiate(spImageTemplate, spContainer, false);
                image.name = $"SP_{spImages.Count + 1}";
                spImages.Add(image);
            }
            for (int i = 0; i < spImages.Count; i++)
            {
                Image image = spImages[i];
                if (image == null) continue;
                bool filled = i < count;
                image.sprite = filled || theme.skillPointEmpty == null ? theme.skillPointFilled : theme.skillPointEmpty;
                image.color = !filled && theme.skillPointEmpty == null
                    ? theme.unfilledSkillPointColor : Color.white;
                image.gameObject.SetActive(i < maximum);

            }
        }

        private void OnDestroy()
        {
            foreach (Image image in spImages)
                if (image != null) Destroy(image.gameObject);
        }

        private void RefreshPlayerPanels()
        {
            if (playerPanels == null) return;

            GameStartSettings settings = GetSettings();
            bool sharedTeam = MatchCompositionRule.UsesSharedTeamCharacter(settings);
            int activeCount = VisiblePanelCount(settings);
            for (int i = 0; i < playerPanels.Length; i++)
            {
                InGamePlayerPanelView panel = playerPanels[i];
                if (panel == null) continue;

                // 2인 1조: 팀 대표(팀에서 번호가 가장 작은 사람) 번호가 낮은 팀이 왼쪽 패널(1)에 온다.
                // 배지에는 그 팀 사람 번호 두 개를 함께 표시하고, 패널 3·4는 숨긴다.
                int characterId = CharacterIdForPanel(settings, i);
                // 2인 1조에서만 팀 패널을 세로 가운데(y = 0)로 옮긴다
                panel.SetSharedTeamPosition(sharedTeam && i < 2);
                if (sharedTeam && i >= 2)
                {
                    panel.HideTeammateBadge();
                }
                else if (sharedTeam)
                {
                    List<int> persons = GetTeamPersons(settings,
                        characterId == (int)PlayerSlot.Player1 ? TeamSlot.TeamA : TeamSlot.TeamB);
                    panel.SetTeamBadges(settings,
                        persons.Count > 0 ? persons[0] : i + 1,
                        persons.Count > 1 ? persons[1] : 0);
                }
                else
                {
                    panel.RefreshTeamNumberImage(settings, i + 1);
                    panel.HideTeammateBadge();
                }
                bool isActive = i < activeCount;
                if (!isActive)
                {
                    panel.gameObject.SetActive(false);
                    continue;
                }

                PlayerController player = playerManager.ActivePlayers[characterId - 1];
                panel.Refresh(player, settings, GetEscapeScore(settings, player));
                var match = OnlineMatchSession.Current;
                if (match != null && i + 1 == match.LocalSlot)
                {
                    string displayed = player.SelectedCharacter != null && !string.IsNullOrWhiteSpace(player.SelectedCharacter.char_Name)
                        ? player.SelectedCharacter.char_Name : player.RuntimeData.PlayerName;
                    foreach (var label in panel.GetComponentsInChildren<TMP_Text>(true))
                        if (label.text == displayed) { label.text = displayed + " (나)"; break; }
                }
            }

            PlayerSlot currentPlayer = turnManager != null && turnManager.CurrentTurn != null
                ? turnManager.CurrentTurn.currentPlayer
                : PlayerSlot.None;
            RefreshTurnHighlights(OnlineMatchSession.Current != null && turnManager != null
                ? turnManager.CurrentPerson : currentPlayer);
            RefreshVictoryConditions();
        }

        private void RefreshVictoryConditions()
        {
            if (playerPanels == null || playerManager == null) return;

            GameStartSettings settings = GetSettings();
            int count = Mathf.Min(playerPanels.Length, VisiblePanelCount(settings));
            for (int i = 0; i < count; i++)
            {
                InGamePlayerPanelView panel = playerPanels[i];
                if (panel == null) continue;
                PlayerController player = playerManager.ActivePlayers[CharacterIdForPanel(settings, i) - 1];
                panel.RefreshVictoryCondition(player, settings, GetEscapeScore(settings, player));
            }
        }

        // 패널(0부터, 왼쪽부터)에 표시할 캐릭터 번호(1부터).
        // 2인 1조: 두 팀 대표의 사람 번호를 비교해 낮은 쪽 팀 캐릭터가 왼쪽(패널 0)에 온다.
        //          예) 빨강 2·3 / 파랑 1·4 → 왼쪽 = 파랑 팀(대표 1P), 오른쪽 = 빨강 팀(대표 2P)
        // 그 외: 패널 번호 = 사람 번호 = 캐릭터 번호
        private static int CharacterIdForPanel(GameStartSettings settings, int panelIndex)
        {
            if (!MatchCompositionRule.UsesSharedTeamCharacter(settings) || panelIndex > 1)
                return panelIndex + 1;
            int redLeader = (int)MatchCompositionRule.GetCharacterSelectionPerson(settings, PlayerSlot.Player1);
            int blueLeader = (int)MatchCompositionRule.GetCharacterSelectionPerson(settings, PlayerSlot.Player2);
            bool blueFirst = blueLeader < redLeader;
            int red = (int)PlayerSlot.Player1, blue = (int)PlayerSlot.Player2;
            return panelIndex == 0 ? (blueFirst ? blue : red) : (blueFirst ? red : blue);
        }

        private int PanelIndexForCharacter(int characterId)
        {
            GameStartSettings settings = GetSettings();
            for (int i = 0; i < playerPanels.Length; i++)
                if (CharacterIdForPanel(settings, i) == characterId) return i;
            return -1;
        }

        // 표시할 패널 수. 2인 1조는 팀 캐릭터 2개만, 그 외에는 참가한 사람 수만큼.
        private int VisiblePanelCount(GameStartSettings settings)
        {
            int activeCount = playerManager != null ? playerManager.ActivePlayers.Count : 0;
            return MatchCompositionRule.UsesSharedTeamCharacter(settings)
                ? Mathf.Min(activeCount, MatchCompositionRule.GetCharacterCount(settings))
                : activeCount;
        }

        // 팀에 속한 사람 번호(1P~4P)를 작은 번호부터 반환한다.
        private static List<int> GetTeamPersons(GameStartSettings settings, TeamSlot team)
        {
            var persons = new List<int>();
            int count = settings != null ? settings.playerCount : 0;
            for (int person = 1; person <= count; person++)
                if (MatchCompositionRule.GetPersonTeamSlot(settings, (PlayerSlot)person) == team)
                    persons.Add(person);
            return persons;
        }

        private int GetEscapeScore(GameStartSettings settings, PlayerController player)
        {
            if (settings == null || player == null || winConditionManager == null ||
                settings.gameMode != GameMode.Escape) return 0;
            TeamSlot team = MatchCompositionRule.GetTeamSlot(settings, (PlayerSlot)player.PlayerId);
            if (OnlineMatchSession.Current is OnlineMatchSession match && !match.IsHost)
                return match.Board?.EscapeScore(team) ?? 0;
            return winConditionManager.GetEscapeCount(team);
        }

        private void RefreshTurnHighlights(PlayerSlot currentPlayer)
        {
            if (playerPanels == null) return;

            // 이전 턴의 표시를 모두 끈 뒤 현재 플레이어만 다시 켭니다.
            for (int i = 0; i < playerPanels.Length; i++)
            {
                InGamePlayerPanelView panel = playerPanels[i];
                if (panel != null) panel.SetTurnState(false);
            }

            SetPlayerTurnState((int)currentPlayer, true);
        }

        private void SetPlayerTurnState(int playerId, bool isCurrentTurn)
        {
            int panelIndex = PanelIndexForCharacter(playerId);
            if (panelIndex < 0 || panelIndex >= playerPanels.Length) return;

            InGamePlayerPanelView panel = playerPanels[panelIndex];
            if (panel != null) panel.SetTurnState(isCurrentTurn);
        }

        private void RefreshTurnInfo()
        {
            if (turnCountText == null && maxTurnCountText == null) return;

            GameStartSettings settings = GetSettings();
            if (turnCountRoot != null)
                turnCountRoot.SetActive(settings == null || settings.gameMode != GameMode.Classic);
            int current = turnManager != null && turnManager.CurrentTurn != null
                ? turnManager.CurrentTurn.roundNumber // 턴 수 = 전원 1바퀴(라운드) 기준
                : 0;
            int maximum = settings != null ? settings.maxTurnCount : 0;

            if (turnCountText != null)
                turnCountText.text = current.ToString();
            if (maxTurnCountText != null)
                maxTurnCountText.text = Mathf.Max(0, maximum).ToString();
        }

        private void RefreshCurrentPlayerSkills()
        {
            PlayerSlot currentPlayer = turnManager != null && turnManager.CurrentTurn != null
                ? turnManager.CurrentTurn.currentPlayer
                : PlayerSlot.None;
            RefreshCurrentPlayerSkills(currentPlayer);
        }

        private void RefreshCurrentPlayerSkills(PlayerSlot currentPlayer)
        {
            if (OnlineMatchSession.Current?.CanLocalAct == false) currentPlayer = PlayerSlot.None;
            CharacterData character = null;
            if (playerManager != null &&
                playerManager.TryGetPlayer((int)currentPlayer, out PlayerController player))
            {
                character = player.SelectedCharacter;
            }

            SetSkillImage(activeSkillImage, character != null ? character.active_Icon : null);

            if (activeSkillTooltip != null)
            {
                activeSkillTooltip.Configure(
                    character != null ? character.active_Icon : null,
                    character != null ? character.active_Name : string.Empty,
                    character != null ? character.active_Desc : string.Empty);
            }

            if (activeSkillButtonController != null)
                activeSkillButtonController.RefreshForCurrentTurn();
        }

        private void RefreshTimers()
        {
            if (turnTimeText != null)
            {
                turnTimeText.text = turnManager != null && turnManager.IsTurnTimerLimited
                    ? FormatTime(turnManager.RemainingTurnSeconds)
                    : "00";
            }
        }

        private GameStartSettings GetSettings()
        {
            if (gameManager != null && gameManager.Settings != null) return gameManager.Settings;
            return turnManager != null ? turnManager.Settings : null;
        }

        private static string FormatTime(float seconds)
        {
            int totalSeconds = Mathf.Max(0, Mathf.CeilToInt(seconds));
            return totalSeconds.ToString("00");
        }

        private static void SetSkillImage(Image target, Sprite sprite)
        {
            if (target == null) return;

            target.sprite = sprite;
            target.enabled = sprite != null;
        }
    }
}
