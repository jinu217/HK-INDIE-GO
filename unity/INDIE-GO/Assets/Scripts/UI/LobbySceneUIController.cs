using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using System.Linq;
using YutArena.Common;
using YutArena.Online;

namespace YutArena.UI
{
    public class LobbySceneUIController : MonoBehaviour
    {
        private readonly GameMode[] gameModeOptions =
        {
            GameMode.Classic,
            GameMode.Escape,
            GameMode.KillTheKing
        };

        private readonly int[] turnTimeOptions = { 30, 40, 50, 60 };

        [Header("Mode")]
        [SerializeField] private GameModeDatabase gameModeDatabase;
        [Tooltip("Classic, Escape, KillTheKing 순서의 카드 표시")]
        [SerializeField] private GameModeCardView[] gameModeCards;
        [Tooltip("Classic, Escape, KillTheKing 순서의 모드 선택 버튼")]
        [SerializeField] private Button[] gameModeButtons;
        [SerializeField] private GameObject[] gameModeFramesOn;
        [SerializeField] private GameObject[] gameModeFramesOff;

        [Header("Mode Rules")]
        [SerializeField] private GameObject classicRules;
        [SerializeField] private GameObject escapeRules;
        [SerializeField] private GameObject killTheKingRules;
        [SerializeField] private Button startPieceCountLeftButton;
        [SerializeField] private Button startPieceCountRightButton;
        [SerializeField] private TMP_Text startPieceCountValueText;
        [SerializeField] private Button escapeTargetLeftButton;
        [SerializeField] private Button escapeTargetRightButton;
        [SerializeField] private TMP_Text escapeTargetValueText;

        [Header("Kill The King Settings")]
        [SerializeField, Range(5, 10)] private int killTheKingSoloHp = YutArena.Managers.KillTheKingManager.TempSoloStartHp;
        [SerializeField, Min(1)] private int killTheKingSharedTeamHp = YutArena.Managers.KillTheKingManager.TempSharedTeamStartHp;
        [SerializeField, Min(1)] private int killTheKingTwoVsTwoHp = YutArena.Managers.KillTheKingManager.TempTwoVsTwoStartHp;
        [SerializeField, Min(1)] private int killTheKingMaxRounds = YutArena.Managers.KillTheKingManager.TempMaxRound;
        [SerializeField, Min(1)] private int killTheKingMinRounds = GameRuleDefine.MinMaxTurnCount;
        [SerializeField, Min(1)] private int killTheKingMaxRoundsLimit = GameRuleDefine.MaxMaxTurnCount;
        [SerializeField] private TMP_Text killTheKingHpTitle;
        [SerializeField] private TMP_Text killTheKingHpValue;
        [SerializeField] private Button killTheKingHpLeftButton;
        [SerializeField] private Button killTheKingHpRightButton;
        [SerializeField] private TMP_Text killTheKingPieceValue;
        [SerializeField] private Button killTheKingPieceLeftButton;
        [SerializeField] private Button killTheKingPieceRightButton;
        [SerializeField] private TMP_Text killTheKingRoundsValue;
        [SerializeField] private Button killTheKingRoundsLeftButton;
        [SerializeField] private Button killTheKingRoundsRightButton;
        [SerializeField] private TMP_Text maxRoundsTitle;

        [Header("Players")]
        [Tooltip("개인전 플레이어 수 설정 영역")]
        [SerializeField] private GameObject playerCountPanel;
        [Tooltip("팀전 설정 영역")]
        [SerializeField] private GameObject teamModePanel;
        [Tooltip("플레이어 수 감소 버튼")]
        [SerializeField] private Button playerCountLeftButton;
        [Tooltip("플레이어 수 증가 버튼")]
        [SerializeField] private Button playerCountRightButton;
        [Tooltip("플레이어 수 텍스트")]
        [SerializeField] private TMP_Text playerCountValueText;
        [SerializeField] private Button soloModeButton;
        [SerializeField] private Button teamModeButton;
        [SerializeField] private GameObject soloModeOn;
        [SerializeField] private GameObject soloModeOff;
        [SerializeField] private GameObject teamModeOn;
        [SerializeField] private GameObject teamModeOff;
        [Tooltip("Team1Btn 및 Team2Btn 순서의 선택 버튼")]
        [SerializeField] private Button[] teamOptionButtons;
        [Tooltip("팀 선택 버튼별 ON 표시")]
        [SerializeField] private GameObject[] teamOptionOn;
        [Tooltip("팀 선택 버튼별 OFF 표시")]
        [SerializeField] private GameObject[] teamOptionOff;
        private TeamMode selectedTeamOption = TeamMode.TeamMode1;
        [Tooltip("1P 입력 장치 이전 버튼")]
        [SerializeField] private Button sharedInputLeftButton;
        [Tooltip("1P 입력 장치 다음 버튼")]
        [SerializeField] private Button sharedInputRightButton;
        [Tooltip("1P 입력 장치 텍스트")]
        [SerializeField] private TMP_Text sharedInputLabel;
        [Tooltip("플레이어 행")]
        [SerializeField] private GameObject[] playerRows;
        [Tooltip("플레이어 팀 텍스트")]
        [SerializeField] private TMP_Text[] playerTeamValueTexts;
        [Tooltip("팀전에서 플레이어별 빨강/파랑을 바꾸는 버튼")]
        [SerializeField] private Button[] playerTeamRightButtons;
        [Tooltip("플레이어 카드의 색상 탭 이미지")]
        [SerializeField] private Image[] playerTabImages;
        [Tooltip("플레이어 카드의 깃발 이미지")]
        [SerializeField] private Image[] playerFlagImages;
        [Tooltip("개인전 플레이어별 탭 이미지")]
        [SerializeField] private Sprite[] soloTabSprites;
        [Tooltip("개인전 플레이어별 깃발 이미지")]
        [SerializeField] private Sprite[] soloFlagSprites;
        [SerializeField] private Sprite redTeamTabSprite;
        [SerializeField] private Sprite blueTeamTabSprite;
        [SerializeField] private Sprite redTeamFlagSprite;
        [SerializeField] private Sprite blueTeamFlagSprite;

        [Header("Map")]
        [SerializeField] private MapDatabase mapDatabase;
        [SerializeField] private Image mapImage;
        [SerializeField] private TMP_Text mapNameText;
        [SerializeField] private TMP_Text mapDescriptionText;
        [Tooltip("맵 이전 버튼")]
        [SerializeField] private Button mapLeftButton;
        [Tooltip("맵 다음 버튼")]
        [SerializeField] private Button mapRightButton;

        [Header("Turn")]
        [Tooltip("턴 길이 감소 버튼")]
        [SerializeField] private Button turnLengthLeftButton;
        [Tooltip("턴 길이 증가 버튼")]
        [SerializeField] private Button turnLengthRightButton;
        [Tooltip("턴 길이 텍스트")]
        [SerializeField] private TMP_Text turnLengthValueText;

        [Header("Time")]
        [Tooltip("턴 시간 감소 버튼")]
        [SerializeField] private Button turnTimeLeftButton;
        [Tooltip("턴 시간 증가 버튼")]
        [SerializeField] private Button turnTimeRightButton;
        [Tooltip("턴 시간 텍스트")]
        [SerializeField] private TMP_Text turnTimeValueText;

        [Header("Navigation")]
        [Tooltip("게임 시작 버튼")]
        [SerializeField] private Button startGameButton;
        [Tooltip("뒤로가기 버튼")]
        [SerializeField] private Button backButton;
        [Tooltip("인게임 씬 이름")]
        [SerializeField] private string inGameSceneName = "InGameScene";
        [Tooltip("시작 씬 이름")]
        [SerializeField] private string startSceneName = "StartScene";

        private int gameModeIndex = 1;
        private int selectedPlayerCount = GameRuleDefine.DefaultPlayerCount;
        private int mapIndex;
        private MapEntry[] maps = System.Array.Empty<MapEntry>();
        private int turnLength = GameRuleDefine.DefaultMaxTurnCount;
        private int turnTimeIndex;
        private int startPieceCount = GameRuleDefine.DefaultPieceCountPerPlayer;
        private int targetEscapeCount = GameRuleDefine.DefaultTargetEscapeCount;
        private bool isTeamMode;
        private readonly int[] playerTeamIndexes = { 1, 2, 1, 2 };
        private ButtonSound startButtonSound;
        private EventSystem navigationEventSystem;
        private bool previousNavigationEvents;
        private OnlinePreGameView onlineRoom;
        private OnlineLobbySnapshot onlineSnapshot;
        private OnlineLobbyPlayer onlineLocalPlayer;
        private bool onlineHost;
        private LobbyControllerJoinInput onlinePlayerIcons;
        private Button onlineReadyButton;
        private TMP_Text onlineReadyLabel;
        private TMP_Text[] onlinePlayerStatus;
        private Button[] onlineKickButtons;
        private bool CanEditSettings => onlineRoom == null || onlineHost;

        internal void BindOnline(OnlinePreGameView room, LobbyControllerJoinInput playerIcons)
        {
            onlineRoom = room;
            onlinePlayerIcons = playerIcons;
            if (onlinePlayerIcons != null) onlinePlayerIcons.enabled = false;
            // Temporary online controls use siblings of the authored controls.
            // Keep the original team labels, buttons and layout intact.
            if (startGameButton != null)
            {
                onlineReadyButton = Instantiate(startGameButton, startGameButton.transform.parent, false);
                onlineReadyButton.name = "TemporaryOnlineReadyButton";
                onlineReadyButton.onClick = new Button.ButtonClickedEvent();
                onlineReadyButton.onClick.AddListener(room.ActivateLobbyPrimary);
                var rect = (RectTransform)onlineReadyButton.transform;
                rect.sizeDelta = new Vector2(320f, rect.sizeDelta.y);
                rect.anchoredPosition += new Vector2(410f, 0f);
                onlineReadyLabel = onlineReadyButton.GetComponentInChildren<TMP_Text>(true);
                onlineReadyButton.gameObject.SetActive(false);
            }
            onlinePlayerStatus = new TMP_Text[GetArrayLength(playerRows)];
            onlineKickButtons = new Button[onlinePlayerStatus.Length];
            for (int i = 0; i < onlinePlayerStatus.Length && i < GetArrayLength(playerTeamValueTexts); i++)
            {
                if (playerTeamValueTexts[i] == null || playerRows[i] == null) continue;
                var label = Instantiate(playerTeamValueTexts[i], playerRows[i].transform, false);
                onlinePlayerStatus[i] = label;
                label.name = "TemporaryOnlinePlayerStatus";
                var rect = label.rectTransform;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
                rect.anchoredPosition = new Vector2(0f, 9f);
                rect.sizeDelta = new Vector2(170f, 74f);
                label.enableAutoSizing = true;
                label.fontSizeMin = 13;
                label.fontSizeMax = 23;
                label.textWrappingMode = TextWrappingModes.NoWrap;
                label.overflowMode = TextOverflowModes.Ellipsis;
                label.richText = false;
                label.raycastTarget = false;
                onlineKickButtons[i] = CreateOnlineKickButton(i, playerRows[i].transform, playerTeamValueTexts[i]);
            }
        }

        private Button CreateOnlineKickButton(int rowIndex, Transform parent, TMP_Text labelTemplate)
        {
            var root = new GameObject("TemporaryOnlineKickButton", typeof(RectTransform), typeof(Image), typeof(Button));
            root.transform.SetParent(parent, false);
            root.layer = parent.gameObject.layer;
            var rect = (RectTransform)root.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.sizeDelta = new Vector2(94f, 28f);
            rect.anchoredPosition = new Vector2(0f, -49f);
            var background = root.GetComponent<Image>();
            background.color = new Color32(132, 48, 45, 255);
            var button = root.GetComponent<Button>();
            button.targetGraphic = background;
            var label = Instantiate(labelTemplate, rect, false);
            label.name = "Label";
            label.text = "추방";
            label.color = Color.white;
            label.enableAutoSizing = true;
            label.fontSizeMin = 13;
            label.fontSizeMax = 18;
            label.alignment = TextAlignmentOptions.Center;
            label.raycastTarget = false;
            var labelRect = label.rectTransform;
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = labelRect.offsetMax = Vector2.zero;
            button.onClick.AddListener(() => KickOnlinePlayer(rowIndex));
            root.SetActive(false);
            return button;
        }

        private void KickOnlinePlayer(int rowIndex)
        {
            if (!onlineHost || onlineRoom == null || onlineSnapshot == null) return;
            var player = onlineSnapshot.players.FirstOrDefault(p => p.slot == rowIndex + 1 && p.isRegistered && !p.isHost);
            if (player != null) onlineRoom.KickLobbyPlayer(player.connectionId);
        }

        internal void RenderOnline(OnlineLobbySnapshot snapshot, int connectionId, bool host)
        {
            onlineSnapshot = snapshot;
            onlineHost = host;
            onlineLocalPlayer = snapshot.players.FirstOrDefault(p => p.connectionId == connectionId && p.isRegistered);
            var settings = snapshot.settings;
            int mode = System.Array.IndexOf(gameModeOptions, (GameMode)settings.gameMode);
            if (mode >= 0) gameModeIndex = mode;
            int map = System.Array.FindIndex(maps, entry => entry.mapType == (MapType)settings.mapType);
            if (map >= 0) mapIndex = map;
            selectedPlayerCount = snapshot.capacity;
            isTeamMode = settings.isTeamMode;
            selectedTeamOption = settings.teamMode;
            startPieceCount = settings.pieceCountPerPlayer;
            targetEscapeCount = settings.targetEscapeCount;
            if (SelectedGameMode == GameMode.Escape) turnLength = settings.maxTurnCount;
            if (SelectedGameMode == GameMode.KillTheKing)
            {
                killTheKingMaxRounds = settings.maxTurnCount;
                if (!isTeamMode) killTheKingSoloHp = settings.killTheKingStartHp;
                else if (selectedTeamOption == TeamMode.TeamMode1) killTheKingSharedTeamHp = settings.killTheKingStartHp;
                else killTheKingTwoVsTwoHp = settings.killTheKingStartHp;
            }
            int timeIndex = System.Array.IndexOf(turnTimeOptions, settings.turnTimeSeconds);
            if (timeIndex >= 0) turnTimeIndex = timeIndex;
            for (int i = 0; i < GetArrayLength(settings.playerTeams) && i < playerTeamIndexes.Length; i++)
                playerTeamIndexes[i] = settings.playerTeams[i];
            RefreshUI();
            SetText(turnTimeValueText, settings.turnTimeSeconds + "초");
            SetText(sharedInputLabel, onlineLocalPlayer?.inputDevice == OnlineInputDevice.Gamepad ? "게임패드" : "키보드");
            SetText(onlineReadyLabel, onlineLocalPlayer?.isReady == true ? "준비 취소" : "준비");
            SetActive(onlineReadyButton?.gameObject, !host);
            SetInteractable(onlineReadyButton, !host && onlineLocalPlayer != null);
            foreach (var button in gameModeButtons ?? System.Array.Empty<Button>())
                if (!host) SetInteractable(button, false);
            // Capacity belongs to the existing Photon room and is fixed at room creation.
            SetInteractable(playerCountLeftButton, false);
            SetInteractable(playerCountRightButton, false);
            SetInteractable(soloModeButton, host);
            SetInteractable(teamModeButton, host && selectedPlayerCount == 4);
            foreach (var button in new[] { mapLeftButton, mapRightButton, turnLengthLeftButton, turnLengthRightButton,
                turnTimeLeftButton, turnTimeRightButton, startPieceCountLeftButton, startPieceCountRightButton,
                escapeTargetLeftButton, escapeTargetRightButton, killTheKingHpLeftButton, killTheKingHpRightButton,
                killTheKingPieceLeftButton, killTheKingPieceRightButton, killTheKingRoundsLeftButton, killTheKingRoundsRightButton })
                if (!host) SetInteractable(button, false);
            foreach (var button in teamOptionButtons ?? System.Array.Empty<Button>())
                if (!host) SetInteractable(button, false);
            SetInteractable(sharedInputLeftButton, onlineLocalPlayer != null);
            SetInteractable(sharedInputRightButton, onlineLocalPlayer != null);

            for (int i = 0; i < GetArrayLength(playerTeamValueTexts); i++)
            {
                var player = snapshot.players.FirstOrDefault(p => p.slot == i + 1 && p.isRegistered);
                var status = player == null ? "참가자 대기 중"
                    : (player.isHost ? "방장" : player.isReady ? "준비 완료" : "준비 대기")
                      + (player == onlineLocalPlayer ? " · 나" : string.Empty);
                if (i < onlinePlayerStatus.Length)
                {
                    string device = player?.inputDevice == OnlineInputDevice.Gamepad ? "게임패드" : "키보드";
                    SetText(onlinePlayerStatus[i], player == null ? status : $"{player.nickname}\n{status}\n{device}");
                    var kick = onlineKickButtons[i];
                    bool canKick = host && player != null && !player.isHost;
                    SetActive(kick?.gameObject, canKick);
                    SetInteractable(kick, canKick);
                }
                onlinePlayerIcons?.SetOnlineDevice(i, player?.inputDevice);
            }
        }

        private GameMode SelectedGameMode
        {
            get { return gameModeOptions[gameModeIndex]; }
        }

        private MapType SelectedMapType
        {
            get { return maps.Length > 0 ? maps[mapIndex].mapType : MapType.Random; }
        }

        private void Awake()
        {
            if (startGameButton != null)
            {
                startButtonSound = startGameButton.GetComponent<ButtonSound>();
            }

            maps = mapDatabase != null ? mapDatabase.GetOrderedMaps() : System.Array.Empty<MapEntry>();
            mapIndex = 0;
            BindButtons();
            RefreshUI();
        }

        private void Update()
        {
            if (onlineRoom != null) return;
            LocalSelectionInput.Poll(selectedPlayerCount);
            if (sharedInputLabel != null)
                sharedInputLabel.text = LocalSelectionInput.SharedGamepadSelected ? "게임패드" : "키보드";
            DisableNavigationEvents();
            RefreshStartAvailability();
        }

        private void ToggleSharedInput()
        {
            if (onlineRoom != null) { onlineRoom.ToggleInputDevice(); return; }
            if (LocalSelectionInput.SharedGamepadSelected)
            {
                LocalSelectionInput.SelectSharedKeyboard();
                return;
            }
            LocalSelectionInput.SelectSharedGamepadMode();
        }

        private void OnEnable()
        {
            DisableNavigationEvents();
        }

        private void DisableNavigationEvents()
        {
            if (navigationEventSystem != null || EventSystem.current == null) return;

            navigationEventSystem = EventSystem.current;
            previousNavigationEvents = navigationEventSystem.sendNavigationEvents;
            // 로비 설정은 포인터로만 조작합니다. Move/Submit/Cancel 입력을 차단합니다.
            navigationEventSystem.sendNavigationEvents = false;
        }

        private void OnDisable()
        {
            if (navigationEventSystem != null)
                navigationEventSystem.sendNavigationEvents = previousNavigationEvents;
            navigationEventSystem = null;
        }

        private void BindButtons()
        {
            for (int i = 0; i < GetArrayLength(gameModeButtons); i++)
            {
                int modeIndex = i;
                AddClick(gameModeButtons[i], () => SelectGameMode(modeIndex));
            }
            AddClick(playerCountLeftButton, PreviousPlayerCount);
            AddClick(playerCountRightButton, NextPlayerCount);
            AddClick(soloModeButton, () => SelectTeamMode(false));
            AddClick(teamModeButton, () => SelectTeamMode(true));
            if (teamOptionButtons != null)
                for (int i = 0; i < teamOptionButtons.Length; i++)
                {
                    int option = i;
                    AddClick(teamOptionButtons[i], () =>
                    {
                        SelectTeamOption((TeamMode)option);
                    });
                }
            AddClick(sharedInputLeftButton, ToggleSharedInput);
            AddClick(sharedInputRightButton, ToggleSharedInput);
            AddClick(mapLeftButton, PreviousMap);
            AddClick(mapRightButton, NextMap);
            AddClick(turnLengthLeftButton, DecreaseTurnLength);
            AddClick(turnLengthRightButton, IncreaseTurnLength);
            AddClick(turnTimeLeftButton, PreviousTurnTime);
            AddClick(turnTimeRightButton, NextTurnTime);
            AddClick(startPieceCountLeftButton, () => ChangeStartPieceCount(-1));
            AddClick(startPieceCountRightButton, () => ChangeStartPieceCount(1));
            AddClick(escapeTargetLeftButton, () => ChangeEscapeTarget(-1));
            AddClick(escapeTargetRightButton, () => ChangeEscapeTarget(1));
            AddClick(killTheKingHpLeftButton, () => ChangeKillTheKingHp(-1));
            AddClick(killTheKingHpRightButton, () => ChangeKillTheKingHp(1));
            AddClick(killTheKingPieceLeftButton, () => ChangeStartPieceCount(-1));
            AddClick(killTheKingPieceRightButton, () => ChangeStartPieceCount(1));
            AddClick(killTheKingRoundsLeftButton, () => ChangeKillTheKingRounds(-1));
            AddClick(killTheKingRoundsRightButton, () => ChangeKillTheKingRounds(1));
            AddClick(startGameButton, StartGame);
            AddClick(backButton, BackToStartScene);

            for (int i = 0; i < GetArrayLength(playerTeamRightButtons); i++)
            {
                int playerIndex = i;
                AddClick(playerTeamRightButtons[i], () => ChangePlayerTeam(playerIndex));
            }
        }

        private void ChangePlayerTeam(int playerIndex)
        {
            if (onlineRoom != null && !onlineHost)
            {
                if (onlineLocalPlayer?.slot == playerIndex + 1)
                    onlineRoom.SelectLobbyTeam(onlineLocalPlayer.team == 1 ? 2 : 1);
                return;
            }
            if (!isTeamMode || playerIndex < 0 || playerIndex >= playerTeamIndexes.Length) return;
            int previousTeam = playerTeamIndexes[playerIndex];
            int targetTeam = previousTeam == 1 ? 2 : 1;
            if (onlineRoom != null && playerTeamIndexes.Count(t => t == targetTeam) >= 2)
            {
                // A full online team needs an atomic swap to preserve both team capacities.
                int counterpart = System.Array.FindIndex(playerTeamIndexes, team => team == targetTeam);
                if (counterpart >= 0) playerTeamIndexes[counterpart] = previousTeam;
            }
            playerTeamIndexes[playerIndex] = targetTeam;
            ApplySettingsChange();
        }

        private void SelectGameMode(int index)
        {
            if (index < 0 || index >= gameModeOptions.Length) return;
            if (!CanEditSettings) return;
            gameModeIndex = index;
            if (SelectedGameMode == GameMode.Classic) selectedTeamOption = TeamMode.TeamMode1;
            NormalizeStartPieceCount();
            ApplySettingsChange();
        }

        private void ChangeStartPieceCount(int step)
        {
            if (!CanEditSettings) return;
            if (SelectedGameMode != GameMode.Escape && SelectedGameMode != GameMode.KillTheKing) return;
            var options = GetStartPieceCountOptions();
            int index = System.Array.IndexOf(options, startPieceCount);
            startPieceCount = options[Mathf.Clamp(index + step, 0, options.Length - 1)];
            ApplySettingsChange();
        }

        private void ChangeEscapeTarget(int step)
        {
            if (!CanEditSettings) return;
            if (SelectedGameMode != GameMode.Escape) return;
            targetEscapeCount = Mathf.Clamp(targetEscapeCount + step,
                GameRuleDefine.MinTargetEscapeCount, GameRuleDefine.MaxTargetEscapeCount);
            ApplySettingsChange();
        }

        private int SelectedKillTheKingHp => !isTeamMode ? killTheKingSoloHp
            : selectedTeamOption == TeamMode.TeamMode1 ? killTheKingSharedTeamHp : killTheKingTwoVsTwoHp;

        private void ChangeKillTheKingHp(int step)
        {
            if (!CanEditSettings) return;
            if (SelectedGameMode != GameMode.KillTheKing) return;
            if (!isTeamMode)
                killTheKingSoloHp = Mathf.Clamp(killTheKingSoloHp + step, 5, 10);
            else
            {
                int hp = (int)System.Math.Max(1L, System.Math.Min(int.MaxValue, (long)SelectedKillTheKingHp + step));
                if (selectedTeamOption == TeamMode.TeamMode1) killTheKingSharedTeamHp = hp;
                else killTheKingTwoVsTwoHp = hp;
            }
            ApplySettingsChange();
        }

        private void ChangeKillTheKingRounds(int step)
        {
            if (!CanEditSettings) return;
            if (SelectedGameMode != GameMode.KillTheKing) return;
            killTheKingMaxRounds = Mathf.Clamp(killTheKingMaxRounds + step,
                Mathf.Max(1, killTheKingMinRounds), Mathf.Max(killTheKingMinRounds, killTheKingMaxRoundsLimit));
            ApplySettingsChange();
        }

        private void RefreshGameModeSelection()
        {
            for (int i = 0; i < GetArrayLength(gameModeCards) && i < gameModeOptions.Length; i++)
            {
                if (gameModeCards[i] != null)
                    gameModeCards[i].Refresh(gameModeDatabase != null
                        ? gameModeDatabase.FindByMode(gameModeOptions[i]) : null);
            }
            for (int i = 0; i < GetArrayLength(gameModeFramesOn); i++)
                SetActive(gameModeFramesOn[i], i == gameModeIndex);
            for (int i = 0; i < GetArrayLength(gameModeFramesOff); i++)
                SetActive(gameModeFramesOff[i], i != gameModeIndex);
        }

        private void PreviousPlayerCount()
        {
            if (onlineRoom != null) return;
            selectedPlayerCount = Mathf.Max(GameRuleDefine.MinDemoPlayerCount, selectedPlayerCount - 1);
            RefreshUI();
        }

        private void NextPlayerCount()
        {
            if (onlineRoom != null) return;
            selectedPlayerCount = Mathf.Min(GameRuleDefine.MaxDemoPlayerCount, selectedPlayerCount + 1);
            RefreshUI();
        }

        private void SelectTeamMode(bool teamMode)
        {
            if (!CanEditSettings) return;
            if (onlineRoom != null && teamMode && selectedPlayerCount != 4) return;
            bool enteringTeamMode = teamMode && !isTeamMode;
            if (onlineRoom != null && enteringTeamMode)
                for (int i = 0; i < playerTeamIndexes.Length; i++) playerTeamIndexes[i] = i % 2 + 1;
            if (teamMode) selectedPlayerCount = GameRuleDefine.DefaultPlayerCount;
            isTeamMode = teamMode && CanUseTeamMode();
            if (enteringTeamMode && SelectedGameMode == GameMode.Escape)
            {
                selectedTeamOption = TeamMode.TeamMode2;
                startPieceCount = 3;
            }
            if (SelectedGameMode == GameMode.Classic) selectedTeamOption = TeamMode.TeamMode1;
            NormalizeStartPieceCount();
            ApplySettingsChange();
        }

        private void SelectTeamOption(TeamMode option)
        {
            if (!CanEditSettings) return;
            if (SelectedGameMode == GameMode.Classic && option == TeamMode.TeamMode2) return;
            selectedTeamOption = option;
            startPieceCount = option == TeamMode.TeamMode1 ? 4 : 3;
            ApplySettingsChange();
        }

        private int[] GetStartPieceCountOptions()
        {
            if (isTeamMode)
                return selectedTeamOption == TeamMode.TeamMode1
                    ? new[] { 2, 4, 6, 8 } : new[] { 2, 3, 4 };
            var options = new int[GameRuleDefine.MaxPieceCountPerPlayer - GameRuleDefine.MinPieceCountPerPlayer + 1];
            for (int i = 0; i < options.Length; i++) options[i] = GameRuleDefine.MinPieceCountPerPlayer + i;
            return options;
        }

        private void NormalizeStartPieceCount()
        {
            var options = GetStartPieceCountOptions();
            if (System.Array.IndexOf(options, startPieceCount) < 0)
                startPieceCount = isTeamMode && selectedTeamOption == TeamMode.TeamMode1 ? 4 : options[0];
        }

        private void RefreshTeamOptionSelection()
        {
            if (teamOptionButtons != null)
                for (int i = 0; i < teamOptionButtons.Length; i++)
                    SetInteractable(teamOptionButtons[i], i != 1 || SelectedGameMode != GameMode.Classic);
            if (teamOptionOn != null)
                for (int i = 0; i < teamOptionOn.Length; i++)
                    SetActive(teamOptionOn[i], i == (int)selectedTeamOption);
            if (teamOptionOff != null)
                for (int i = 0; i < teamOptionOff.Length; i++)
                    SetActive(teamOptionOff[i], i != (int)selectedTeamOption);
        }

        private void RefreshMap()
        {
            MapEntry map = maps.Length > 0 ? maps[mapIndex] : null;
            SetText(mapNameText, map != null ? GetMapDisplayName(map) : string.Empty);
            SetText(mapDescriptionText, map != null ? map.description : string.Empty);
            if (mapImage != null)
            {
                mapImage.sprite = map != null ? map.image : null;
                mapImage.enabled = mapImage.sprite != null;
            }
            SetInteractable(mapLeftButton, maps.Length > 1);
            SetInteractable(mapRightButton, maps.Length > 1);
        }

        private void PreviousMap()
        {
            if (!CanEditSettings) return;
            mapIndex = WrapIndex(mapIndex - 1, maps.Length);
            ApplySettingsChange();
        }

        private void NextMap()
        {
            if (!CanEditSettings) return;
            mapIndex = WrapIndex(mapIndex + 1, maps.Length);
            ApplySettingsChange();
        }

        private void ApplySettingsChange()
        {
            if (onlineRoom == null) RefreshUI();
            else onlineRoom.UpdateSettings(CreateRoomSettingsData());
        }

        private void DecreaseTurnLength()
        {
            if (!CanEditSettings) return;
            turnLength = Mathf.Max(GameRuleDefine.MinMaxTurnCount, turnLength - 1);
            ApplySettingsChange();
        }

        private void IncreaseTurnLength()
        {
            if (!CanEditSettings) return;
            turnLength = Mathf.Min(GameRuleDefine.MaxMaxTurnCount, turnLength + 1);
            ApplySettingsChange();
        }

        private void PreviousTurnTime()
        {
            if (!CanEditSettings) return;
            turnTimeIndex = Mathf.Max(0, turnTimeIndex - 1);
            ApplySettingsChange();
        }

        private void NextTurnTime()
        {
            if (!CanEditSettings) return;
            turnTimeIndex = Mathf.Min(turnTimeOptions.Length - 1, turnTimeIndex + 1);
            ApplySettingsChange();
        }

        private void RefreshUI()
        {
            if (!CanUseTeamMode())
            {
                isTeamMode = false;
            }

            RefreshGameModeSelection();
            SetActive(classicRules, SelectedGameMode == GameMode.Classic);
            SetActive(escapeRules, SelectedGameMode == GameMode.Escape);
            SetActive(killTheKingRules, SelectedGameMode == GameMode.KillTheKing);
            SetText(maxRoundsTitle, "최대 턴 수"); // 킬 더 킹도 같은 이름 사용
            SetText(killTheKingHpTitle, isTeamMode ? "팀 HP" : "HP");
            SetText(killTheKingHpValue, SelectedKillTheKingHp.ToString());
            SetText(killTheKingPieceValue, startPieceCount.ToString());
            SetText(killTheKingRoundsValue, killTheKingMaxRounds + "턴");
            SetActive(killTheKingHpLeftButton != null ? killTheKingHpLeftButton.gameObject : null, true);
            SetActive(killTheKingHpRightButton != null ? killTheKingHpRightButton.gameObject : null, true);
            SetInteractable(killTheKingHpLeftButton, SelectedKillTheKingHp > (isTeamMode ? 1 : 5));
            SetInteractable(killTheKingHpRightButton, SelectedKillTheKingHp < (isTeamMode ? int.MaxValue : 10));
            SetInteractable(killTheKingRoundsLeftButton, killTheKingMaxRounds > killTheKingMinRounds);
            SetInteractable(killTheKingRoundsRightButton, killTheKingMaxRounds < killTheKingMaxRoundsLimit);
            SetText(startPieceCountValueText, startPieceCount.ToString());
            SetText(escapeTargetValueText, targetEscapeCount.ToString());
            var pieceOptions = GetStartPieceCountOptions();
            SetInteractable(killTheKingPieceLeftButton, startPieceCount > pieceOptions[0]);
            SetInteractable(killTheKingPieceRightButton, startPieceCount < pieceOptions[pieceOptions.Length - 1]);
            SetInteractable(startPieceCountLeftButton, startPieceCount > pieceOptions[0]);
            SetInteractable(startPieceCountRightButton, startPieceCount < pieceOptions[pieceOptions.Length - 1]);
            SetInteractable(escapeTargetLeftButton, targetEscapeCount > GameRuleDefine.MinTargetEscapeCount);
            SetInteractable(escapeTargetRightButton, targetEscapeCount < GameRuleDefine.MaxTargetEscapeCount);
            SetText(playerCountValueText, selectedPlayerCount + "명");
            SetActive(playerCountPanel, !isTeamMode);
            SetActive(teamModePanel, isTeamMode);
            SetActive(soloModeOn, !isTeamMode);
            SetActive(soloModeOff, isTeamMode);
            SetActive(teamModeOn, isTeamMode);
            SetActive(teamModeOff, !isTeamMode);
            RefreshTeamOptionSelection();
            RefreshMap();
            SetText(turnLengthValueText, turnLength + "턴");
            SetText(turnTimeValueText, turnTimeOptions[turnTimeIndex] + "초");

            SetInteractable(playerCountLeftButton, selectedPlayerCount > GameRuleDefine.MinDemoPlayerCount);
            SetInteractable(playerCountRightButton, selectedPlayerCount < GameRuleDefine.MaxDemoPlayerCount);
            SetInteractable(soloModeButton, true);
            SetInteractable(teamModeButton, true);
            SetInteractable(turnLengthLeftButton, turnLength > GameRuleDefine.MinMaxTurnCount);
            SetInteractable(turnLengthRightButton, turnLength < GameRuleDefine.MaxMaxTurnCount);
            SetInteractable(turnTimeLeftButton, turnTimeIndex > 0);
            SetInteractable(turnTimeRightButton, turnTimeIndex < turnTimeOptions.Length - 1);

            RefreshPlayerRows();

            RefreshStartAvailability();
        }

        private void RefreshStartAvailability()
        {
            SetInteractable(startGameButton, onlineRoom == null ? CanStartGame()
                : onlineHost && onlineSnapshot?.CanStart == true);
        }

        private void RefreshPlayerRows()
        {
            for (int i = 0; i < GetArrayLength(playerRows); i++)
            {
                SetActive(playerRows[i], i < selectedPlayerCount);
            }

            for (int i = 0; i < GetArrayLength(playerTeamValueTexts); i++)
            {
                SetText(playerTeamValueTexts[i], GetTeamLabel(i));
                SetActive(playerTeamValueTexts[i] != null ? playerTeamValueTexts[i].gameObject : null, i < selectedPlayerCount);
            }

            for (int i = 0; i < GetArrayLength(playerTeamRightButtons); i++)
            {
                Button button = playerTeamRightButtons[i];
                bool show = i < selectedPlayerCount && isTeamMode;
                SetActive(button != null ? button.gameObject : null, show);
                SetInteractable(button, show && (onlineRoom == null || onlineHost || onlineLocalPlayer?.slot == i + 1));
            }

            for (int i = 0; i < GetArrayLength(playerTabImages); i++)
            {
                if (playerTabImages[i] != null)
                    playerTabImages[i].sprite = isTeamMode
                        ? (playerTeamIndexes[i] == 1 ? redTeamTabSprite : blueTeamTabSprite)
                        : soloTabSprites[i];
            }

            for (int i = 0; i < GetArrayLength(playerFlagImages); i++)
            {
                if (playerFlagImages[i] != null)
                    playerFlagImages[i].sprite = isTeamMode
                        ? (playerTeamIndexes[i] == 1 ? redTeamFlagSprite : blueTeamFlagSprite)
                        : soloFlagSprites[i];
            }

        }

        private bool CanStartGame()
        {
            if (!LocalSelectionInput.SharedInputAvailable)
                return false;

            if (selectedPlayerCount < GameRuleDefine.MinDemoPlayerCount || selectedPlayerCount > GameRuleDefine.MaxDemoPlayerCount)
                return false;

            if (isTeamMode)
            {
                if (!CanUseTeamMode()) return false;
                if (!HasBalancedTeams()) return false;
            }

            return true;
        }

        private bool HasBalancedTeams()
        {
            int redCount = 0;
            int blueCount = 0;

            for (int i = 0; i < selectedPlayerCount; i++)
            {
                if (playerTeamIndexes[i] == 1) redCount++;
                else if (playerTeamIndexes[i] == 2) blueCount++;
            }

            return redCount == 2 && blueCount == 2;
        }

        private void StartGame()
        {
            if (onlineRoom != null) { if (onlineHost) onlineRoom.ActivateLobbyPrimary(); return; }
            if (!CanStartGame())
            {
                PlayInvalidStartSound();
                return;
            }

            RoomSettingsData roomSettings = CreateRoomSettingsData();
            GameStartSettingsHolder.CurrentRoomSettings = roomSettings;
            GameStartSettingsHolder.Current = roomSettings.ToGameStartSettings();

            if (string.IsNullOrWhiteSpace(inGameSceneName))
            {
                Debug.LogWarning("In-game scene name is empty.");
                return;
            }

            SceneManager.LoadScene(inGameSceneName);
        }

        private void PlayInvalidStartSound()
        {
            if (startButtonSound != null)
            {
                startButtonSound.PlayInvalidClickSound();
            }
        }

        public RoomSettingsData GetCurrentRoomSettingsData()
        {
            return CreateRoomSettingsData();
        }

        public string GetCurrentRoomSettingsJson()
        {
            return CreateRoomSettingsData().ToJson();
        }

        private RoomSettingsData CreateRoomSettingsData()
        {
            return new RoomSettingsData
            {
                gameMode = (int)SelectedGameMode,
                mapType = (int)SelectedMapType,
                matchComposition = (int)GetMatchComposition(),
                playerCount = selectedPlayerCount,
                pieceCountPerPlayer = SelectedGameMode == GameMode.Escape || SelectedGameMode == GameMode.KillTheKing
                    ? startPieceCount : GameRuleDefine.DefaultPieceCountPerPlayer,
                targetEscapeCount = SelectedGameMode == GameMode.Escape
                    ? targetEscapeCount : GameRuleDefine.DefaultTargetEscapeCount,
                maxTurnCount = SelectedGameMode == GameMode.Classic ? 0
                    : SelectedGameMode == GameMode.KillTheKing ? killTheKingMaxRounds : turnLength,
                killTheKingStartHp = SelectedGameMode == GameMode.KillTheKing ? SelectedKillTheKingHp : 0,
                turnTimeSeconds = turnTimeOptions[turnTimeIndex],
                isTeamMode = isTeamMode,
                teamMode = selectedTeamOption,
                playerTeams = CreatePlayerTeamData()
            };
        }

        private int[] CreatePlayerTeamData()
        {
            int[] teams = new int[selectedPlayerCount];

            for (int i = 0; i < teams.Length; i++)
            {
                teams[i] = isTeamMode ? playerTeamIndexes[i] : 0;
            }

            return teams;
        }

        private MatchComposition GetMatchComposition()
        {
            if (isTeamMode)
            {
                return MatchComposition.TwoVsTwo;
            }

            switch (selectedPlayerCount)
            {
                case 2:
                    return MatchComposition.OneVsOne;
                case 3:
                    return MatchComposition.OneVsOneVsOne;
                case 4:
                    return MatchComposition.OneVsOneVsOneVsOne;
                default:
                    return MatchComposition.None;
            }
        }

        private void BackToStartScene()
        {
            if (onlineRoom != null) { onlineRoom.LeaveRoom(); return; }
            if (string.IsNullOrWhiteSpace(startSceneName))
            {
                Debug.LogWarning("Start scene name is empty.");
                return;
            }

            SceneManager.LoadScene(startSceneName);
        }

        private bool CanUseTeamMode()
        {
            return selectedPlayerCount == GameRuleDefine.DefaultPlayerCount;
        }

        private string GetTeamLabel(int playerIndex)
        {
            if (playerIndex < 0 || playerIndex >= selectedPlayerCount) return string.Empty;
            if (isTeamMode) return playerTeamIndexes[playerIndex] == 1 ? "빨강" : "파랑";

            switch (playerIndex)
            {
                case 0: return "빨강";
                case 1: return "파랑";
                case 2: return "초록";
                case 3: return "노랑";
                default: return string.Empty;
            }
        }

        private static string GetMapDisplayName(MapEntry map)
        {
            switch (map.mapType)
            {
                case MapType.Random: return "무작위";
                case MapType.Basic: return "기본";
                case MapType.Korean: return "한국";
                case MapType.Grassland: return "초원";
                default: return map.mapName;
            }
        }

        private static int WrapIndex(int index, int length)
        {
            if (length <= 0)
            {
                return 0;
            }

            if (index < 0)
            {
                return length - 1;
            }

            if (index >= length)
            {
                return 0;
            }

            return index;
        }

        private static int GetArrayLength<T>(T[] array)
        {
            return array != null ? array.Length : 0;
        }

        private static void AddClick(Button button, UnityEngine.Events.UnityAction action)
        {
            if (button != null)
            {
                button.onClick.AddListener(action);
            }
        }

        private static void SetInteractable(Selectable selectable, bool interactable)
        {
            if (selectable != null)
            {
                selectable.interactable = interactable;
            }
        }

        private static void SetActive(GameObject target, bool active)
        {
            if (target != null)
            {
                target.SetActive(active);
            }
        }

        private static void SetText(TMP_Text text, string value)
        {
            if (text != null)
            {
                text.text = value;
            }
        }
    }
}
