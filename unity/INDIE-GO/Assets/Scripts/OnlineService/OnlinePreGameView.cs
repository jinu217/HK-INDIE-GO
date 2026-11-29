using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using YutArena.Common;
using Button = UnityEngine.UI.Button;
using Image = UnityEngine.UI.Image;

namespace YutArena.Online
{
    public sealed class OnlinePreGameView : MonoBehaviour
    {
        private enum Screen { Closed, Connect, Menu, Create, List, Password, Lobby }
        [Serializable]
        private sealed class Seat
        {
            public TMP_Text nameLabel;
            public TMP_Text statusLabel;
        }

        [Header("Connection")]
        [SerializeField] private NetworkRunner runnerPrefab;
        [SerializeField] private string region = "kr";
        [SerializeField] private GameObject connectPanel, menuPanel, createPanel, listPanel, passwordPanel, lobbyPanel;
        [SerializeField] private GameObject backdrop;
        [SerializeField] private TMP_Text connectionText, listMessage, createMessage, passwordMessage, lobbyMessage;
        [SerializeField] private Image[] connectionDiamonds;
        [SerializeField] private Sprite activeDiamond, emptyDiamond;
        [SerializeField] private Button connectCancel, menuBack, createMenu, listMenu;
        [Header("Room creation")]
        [SerializeField] private TMP_InputField roomName, hostNickname, createPassword;
        [SerializeField] private Button publicButton, unlistedButton, passwordToggle, createEye, createSubmit, createBack;
        [SerializeField] private Sprite optionActive, optionInactive, checkboxOn, checkboxOff, eyeShow, eyeHide;
        [SerializeField] private Color activeOptionText = new Color32(253, 245, 226, 255);
        [SerializeField] private Color inactiveOptionText = new Color32(41, 34, 25, 255);
        [SerializeField] private Button capacityOption, compositionOption;
        [SerializeField] private TMP_Text capacityText, compositionText;
        [Header("Room search and admission")]
        [SerializeField] private TMP_InputField joinNickname, roomCode, joinPassword;
        [SerializeField] private Transform rows;
        [SerializeField] private OnlinePreGameRow rowTemplate;
        [SerializeField] private TMP_Text emptyList, passwordRoomName;
        [SerializeField] private Button refresh, joinSelected, joinCode, listBack, passwordEye, passwordSubmit, passwordBack;
        [Header("Waiting room")]
        [SerializeField] private TMP_Text lobbyTitle, lobbyCode, lobbyConditions, readyText, modeText, mapText, lobbyCompositionText;
        [SerializeField] private Button copy, invite, ready, start, quit, modeOption, mapOption, lobbyCompositionOption, teamOne, teamTwo;
        [SerializeField] private Seat[] seats;

        private readonly List<OnlinePreGameRow> renderedRows = new();
        private PhotonFusionTransport transport;
        private OnlineLobbyService service;
        private OnlineMatchSession match;
        private bool endingMatch;
        private bool enterPick;
        private string matchEnd;
        private CancellationTokenSource operation;
        private Screen screen;
        private string selectedId, targetId;
        private bool visible = true, usePassword, revealCreate, revealJoin, closing, destroyed;
        private int capacity = 4;
        private int composition;
        private string defaultConnectionMessage;
        private TMP_Text publicLabel, unlistedLabel;

        private void Awake()
        {
            var options = new OnlineOptions { Region = region };
            transport = new PhotonFusionTransport(() =>
            {
                var runner = Instantiate(runnerPrefab);
                DontDestroyOnLoad(runner.gameObject);
                return runner;
            }, options);
            transport.RunnerReleased += runner => { if (runner != null) Destroy(runner.gameObject); };
            service = new OnlineLobbyService(transport, options.ConnectionTimeoutSeconds);
            service.RoomsChanged += RenderRooms;
            service.LobbyChanged += RenderLobby;
            service.Error += ReportServiceError;
            service.MatchReceived += ReceiveMatch;
            SceneManager.sceneLoaded += HandleSceneLoaded;
            defaultConnectionMessage = connectionText.text;
            publicLabel = publicButton.GetComponentInChildren<TMP_Text>();
            unlistedLabel = unlistedButton.GetComponentInChildren<TMP_Text>();

            connectCancel.onClick.AddListener(BackToTitle);
            menuBack.onClick.AddListener(BackToTitle);
            createMenu.onClick.AddListener(() => { if (operation == null) Show(Screen.Create); });
            listMenu.onClick.AddListener(() => GoBack(Screen.List));
            publicButton.onClick.AddListener(() => { visible = true; RenderCreateOptions(); });
            unlistedButton.onClick.AddListener(() => { visible = false; RenderCreateOptions(); });
            passwordToggle.onClick.AddListener(() =>
            {
                usePassword = !usePassword;
                if (!usePassword) createPassword.SetTextWithoutNotify(string.Empty);
                RenderCreateOptions();
            });
            createEye.onClick.AddListener(() => TogglePassword(createPassword, createEye, ref revealCreate));
            passwordEye.onClick.AddListener(() => TogglePassword(joinPassword, passwordEye, ref revealJoin));
            capacityOption.onClick.AddListener(() => { if (composition == 0) capacity = capacity == 4 ? 2 : capacity + 1; RenderCreateOptions(); });
            compositionOption.onClick.AddListener(() => { composition = (composition + 1) % 3; RenderCreateOptions(); });
            createSubmit.onClick.AddListener(CreateRoom);
            createBack.onClick.AddListener(() => GoBack(Screen.Menu));
            refresh.onClick.AddListener(Refresh);
            joinSelected.onClick.AddListener(JoinSelection);
            joinCode.onClick.AddListener(JoinByCode);
            listBack.onClick.AddListener(() => GoBack(Screen.Menu));
            passwordSubmit.onClick.AddListener(() => Join(targetId, joinPassword.text));
            passwordBack.onClick.AddListener(() => GoBack(Screen.List));
            quit.onClick.AddListener(LeaveRoom);
            copy.onClick.AddListener(() => CopyCode(false));
            invite.onClick.AddListener(() => CopyCode(true));
            ready.onClick.AddListener(ToggleReady);
            start.onClick.AddListener(ShowStartBoundary);
            modeOption.onClick.AddListener(() => ChangeSettings(s => s.gameMode = (s.gameMode + 1) % 3));
            mapOption.onClick.AddListener(() => ChangeSettings(s => s.mapType = s.mapType == (int)MapType.Korean ? (int)MapType.Random : s.mapType + 1));
            lobbyCompositionOption.onClick.AddListener(() => ChangeSettings(s => { if (s.isTeamMode) s.teamMode = s.teamMode == TeamMode.TeamMode1 ? TeamMode.TeamMode2 : TeamMode.TeamMode1; }));
            teamOne.onClick.AddListener(() => ApplyLobbyAction(() => service.SetTeam(1)));
            teamTwo.onClick.AddListener(() => ApplyLobbyAction(() => service.SetTeam(2)));
            RenderCreateOptions();
            Show(Screen.Closed);
        }

        public void Open()
        {
            if (screen != Screen.Closed || operation != null) return;
            closing = false;
            connectionText.text = defaultConnectionMessage;
            Show(Screen.Connect);
            Run(async token =>
            {
                await service.BrowseRoomsAsync(token);
                Show(Screen.Menu);
            }, connectionText);
        }

        private void Show(Screen next)
        {
            if (destroyed || (closing && next != Screen.Closed)) return;
            screen = next;
            bool showTitle = next == Screen.Menu || next == Screen.List;
            backdrop.SetActive(next != Screen.Closed);
            connectPanel.SetActive(next == Screen.Connect);
            menuPanel.SetActive(next == Screen.Menu);
            createPanel.SetActive(next == Screen.Create);
            listPanel.SetActive(next == Screen.List || next == Screen.Password);
            passwordPanel.SetActive(next == Screen.Password);
            lobbyPanel.SetActive(next == Screen.Lobby);
            if (next == Screen.List) RenderRooms(service.Rooms);
            if (next == Screen.Lobby) RenderLobby(service.Lobby);
            if (showTitle && UnityEngine.EventSystems.EventSystem.current != null)
                UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);
        }

        internal OnlineState ConnectionState => service.State;
        internal OnlineLobbySnapshot Room => service.Lobby;

        internal async Task HostRoomAsync(CreateOnlineRoom request, CancellationToken cancellationToken)
        {
            await service.CreateRoomAsync(request, cancellationToken);
            lobbyMessage.text = string.Empty;
            Show(Screen.Lobby);
        }

        private void Update()
        {
            if (endingMatch) return;
            if (matchEnd != null)
            {
                FinishMatch();
                return;
            }
            if (enterPick)
            {
                enterPick = false;
                SceneManager.LoadScene("ChampionPickScene");
                return;
            }
            match?.Tick();
            if (screen == Screen.Closed) return;
            if (screen == Screen.Connect)
            {
                int active = Mathf.FloorToInt(Time.unscaledTime * 2.5f) % connectionDiamonds.Length;
                for (int i = 0; i < connectionDiamonds.Length; i++)
                    connectionDiamonds[i].sprite = i == active ? activeDiamond : emptyDiamond;
            }
            if (!GameInput.UiPressed(UiAction.Cancel)) return;
            switch (screen)
            {
                case Screen.Connect:
                case Screen.Menu: BackToTitle(); break;
                case Screen.Create:
                case Screen.List: GoBack(Screen.Menu); break;
                case Screen.Password: GoBack(Screen.List); break;
                case Screen.Lobby: LeaveRoom(); break;
            }
        }

        private async void FinishMatch()
        {
            endingMatch = true;
            Debug.Log(matchEnd);
            match?.Dispose();
            match = null;
            GameStartSettingsHolder.Current = null;
            GameStartSettingsHolder.CurrentRoomSettings = null;
            CharacterSelectionResult.Clear();
            Time.timeScale = 1;
            // Complete the old Runner shutdown before the next title view can open a room.
            try { await service.LeaveAsync(); }
            catch (Exception error) { if (!destroyed) Debug.LogWarning(error.Message); }
            if (destroyed) return;
            Destroy(gameObject);
            if (SceneManager.GetActiveScene().name != "StartScene") SceneManager.LoadScene("StartScene");
        }

        private void GoBack(Screen destination)
        {
            if (operation != null) return;
            if (screen == Screen.Password) joinPassword.SetTextWithoutNotify(string.Empty);
            Show(destination);
            if (service.State == OnlineState.Offline && destination == Screen.List) BrowseAgain();
        }

        private void BackToTitle()
        {
            if (closing) return;
            closing = true;
            if (operation != null) operation.Cancel();
            else FinishClose();
        }

        private async void FinishClose()
        {
            try { if (!destroyed && service.State != OnlineState.Offline) await service.LeaveAsync(); }
            catch (Exception exception) { if (!destroyed) Debug.LogWarning(exception.Message); }
            finally { Show(Screen.Closed); closing = false; }
        }

        private async void Run(Func<CancellationToken, Task> action, TMP_Text feedback, Action<Exception> failed = null)
        {
            if (operation != null || closing || destroyed) return;
            var source = new CancellationTokenSource();
            operation = source;
            try { await action(source.Token); }
            catch (Exception exception)
            {
                if (!closing && !destroyed)
                {
                    feedback.text = exception is OperationCanceledException ? "연결 시간이 초과됐습니다. 다시 시도해 주세요." : exception.Message;
                    failed?.Invoke(exception);
                }
            }
            finally
            {
                operation = null;
                source.Dispose();
                if (destroyed) await service.DisposeAsync();
                else if (closing) FinishClose();
                else if (screen == Screen.List && service.State == OnlineState.Offline && failed != null) BrowseAgain();
            }
        }

        private void Refresh()
        {
            if (operation != null) return;
            listMessage.text = "방 목록을 새로 불러오는 중입니다…";
            BrowseAgain();
        }

        private void BrowseAgain() => Run(async token =>
        {
            await service.BrowseRoomsAsync(token);
            if (listMessage.text == "방 목록을 새로 불러오는 중입니다…") listMessage.text = string.Empty;
        }, listMessage);

        private void CreateRoom()
        {
            if (operation != null) return;
            if (usePassword && string.IsNullOrWhiteSpace(createPassword.text))
            {
                createMessage.text = "비밀번호를 입력해 주세요.";
                return;
            }
            var settings = LobbyRules.DefaultSettings(composition == 0 ? capacity : 4, composition != 0);
            if (composition == 2) settings.teamMode = TeamMode.TeamMode2;
            var request = new CreateOnlineRoom
            {
                RoomName = roomName.text,
                Nickname = hostNickname.text,
                IsVisible = visible,
                Password = usePassword ? createPassword.text : null,
                Settings = settings
            };
            createMessage.text = "방을 만드는 중입니다…";
            Run(async token =>
            {
                await HostRoomAsync(request, token);
                createPassword.SetTextWithoutNotify(string.Empty);
                createMessage.text = string.Empty;
            }, createMessage);
        }

        private void RenderCreateOptions()
        {
            publicButton.image.sprite = visible ? optionActive : optionInactive;
            unlistedButton.image.sprite = visible ? optionInactive : optionActive;
            publicLabel.color = visible ? activeOptionText : inactiveOptionText;
            unlistedLabel.color = visible ? inactiveOptionText : activeOptionText;
            passwordToggle.image.sprite = usePassword ? checkboxOn : checkboxOff;
            createPassword.interactable = usePassword;
            createEye.interactable = usePassword;
            capacityText.text = (composition == 0 ? capacity : 4) + "명";
            capacityOption.interactable = composition == 0;
            compositionText.text = composition == 0 ? "개인전" : composition == 1 ? "2인 1조" : "2대2";
        }

        private void TogglePassword(TMP_InputField field, Button eye, ref bool revealed)
        {
            revealed = !revealed;
            field.inputType = revealed ? TMP_InputField.InputType.Standard : TMP_InputField.InputType.Password;
            field.ForceLabelUpdate();
            eye.image.sprite = revealed ? eyeShow : eyeHide;
        }

        private void RenderRooms(IReadOnlyList<OnlineRoomInfo> items)
        {
            if (destroyed) return;
            foreach (var row in renderedRows)
            {
                row.gameObject.SetActive(false);
                Destroy(row.gameObject);
            }
            renderedRows.Clear();
            if (!items.Any(r => r.SessionId == selectedId) && operation == null) selectedId = null;
            foreach (var room in items)
            {
                var row = Instantiate(rowTemplate, rows);
                row.Bind(room, SelectRoom, JoinRoomFromList);
                row.gameObject.SetActive(true);
                renderedRows.Add(row);
            }
            emptyList.gameObject.SetActive(items.Count == 0);
            SyncSelection();
        }

        private void SelectRoom(string id)
        {
            if (operation != null) return;
            selectedId = id;
            SyncSelection();
        }

        private void SyncSelection()
        {
            foreach (var row in renderedRows) row.SetSelected(row.Room.SessionId == selectedId);
            joinSelected.interactable = service.Rooms.Any(r => r.SessionId == selectedId && r.CanJoin);
        }

        private void JoinSelection()
        {
            var room = service.Rooms.FirstOrDefault(r => r.SessionId == selectedId);
            if (room != null) JoinRoomFromList(room);
        }

        private void JoinRoomFromList(OnlineRoomInfo room)
        {
            if (operation != null) return;
            if (!room.CanJoin)
            {
                listMessage.text = room.IsOpen ? "방 인원이 가득 찼습니다." : "현재 참가할 수 없는 방입니다.";
                return;
            }
            if (room.RequiresPassword) PromptPassword(room.SessionId, room.RoomName);
            else Join(room.SessionId, null);
        }

        private void JoinByCode()
        {
            if (!Guid.TryParse(roomCode.text.Trim(), out var id)) { listMessage.text = "올바른 방 코드를 입력해 주세요."; return; }
            var listed = service.Rooms.FirstOrDefault(r => r.SessionId == id.ToString("N"));
            if (listed != null) JoinRoomFromList(listed);
            else Join(id.ToString("N"), null);
        }

        private void PromptPassword(string id, string displayName)
        {
            targetId = id;
            passwordRoomName.text = displayName;
            passwordMessage.text = string.Empty;
            joinPassword.SetTextWithoutNotify(string.Empty);
            if (revealJoin) TogglePassword(joinPassword, passwordEye, ref revealJoin);
            Show(Screen.Password);
        }

        private void Join(string id, string password)
        {
            if (operation != null || string.IsNullOrEmpty(id)) return;
            bool prompted = screen == Screen.Password;
            var feedback = prompted ? passwordMessage : listMessage;
            if (prompted && string.IsNullOrWhiteSpace(password)) { feedback.text = "비밀번호를 입력해 주세요."; return; }
            string label = service.Rooms.FirstOrDefault(r => r.SessionId == id)?.RoomName ?? "코드로 참가하는 방";
            feedback.text = "대기실에 참가하는 중입니다…";
            Run(async token =>
            {
                await service.JoinRoomAsync(id, joinNickname.text, password, token);
                joinPassword.SetTextWithoutNotify(string.Empty);
                feedback.text = string.Empty;
                lobbyMessage.text = string.Empty;
                Show(Screen.Lobby);
            }, feedback, error =>
            {
                if (!prompted && error is OnlineServiceException online && online.Code == OnlineErrorCode.PasswordRequired)
                    PromptPassword(id, label);
            });
        }

        private void RenderLobby(OnlineLobbySnapshot snapshot)
        {
            if (destroyed || snapshot == null) return;
            lobbyTitle.text = snapshot.roomName;
            lobbyCode.text = snapshot.sessionId;
            bool host = service.IsHost;
            bool teams = snapshot.settings.isTeamMode;
            modeText.text = OnlineLobbyLabels.Mode(snapshot.settings.gameMode);
            mapText.text = OnlineLobbyLabels.Map(snapshot.settings.mapType);
            lobbyCompositionText.text = OnlineLobbyLabels.Composition(snapshot.settings);
            lobbyConditions.text = $"정원 {snapshot.capacity}명  ·  {snapshot.settings.turnTimeSeconds}초/턴";
            modeOption.interactable = host;
            mapOption.interactable = host;
            lobbyCompositionOption.interactable = host && teams;
            teamOne.gameObject.SetActive(teams);
            teamTwo.gameObject.SetActive(teams);
            ready.gameObject.SetActive(!host);
            start.gameObject.SetActive(host);
            start.interactable = snapshot.CanStart;
            var me = snapshot.players.FirstOrDefault(p => p.connectionId == service.LocalPlayerId);
            readyText.text = me != null && me.isReady ? "준비 취소" : "준비";
            for (int i = 0; i < seats.Length; i++)
            {
                var person = snapshot.players.FirstOrDefault(p => p.slot == i + 1 && p.isRegistered);
                seats[i].nameLabel.text = person?.nickname ?? (i < snapshot.capacity ? "참가자 대기 중" : "사용하지 않는 자리");
                seats[i].statusLabel.text = person == null ? "—" : (person.isHost ? "방장" : person.isReady ? "준비 완료" : "준비 대기")
                    + (teams ? $"  ·  {person.team}팀" : string.Empty) + (person == me ? "  ·  나" : string.Empty);
            }
        }

        private void ApplyLobbyAction(Action action)
        {
            if (operation != null) return;
            lobbyMessage.text = string.Empty;
            try { action(); }
            catch (OnlineServiceException exception) { lobbyMessage.text = exception.Message; }
        }

        private void ToggleReady() => ApplyLobbyAction(() =>
        {
            var local = service.Lobby?.players.FirstOrDefault(p => p.connectionId == service.LocalPlayerId);
            if (local != null) service.SetReady(!local.isReady);
        });

        private void ChangeSettings(Action<RoomSettingsData> change) => ApplyLobbyAction(() =>
        {
            var settings = service.Lobby?.settings;
            if (settings == null || !service.IsHost) return;
            change(settings);
            service.UpdateRoomSettings(settings);
        });

        private void ShowStartBoundary() => ApplyLobbyAction(StartMatch);

        internal void StartMatch()
        {
            if (match != null || endingMatch || !service.IsHost || service.State != OnlineState.InLobby) return;
            // Only the current authoritative readiness snapshot can start a match.
            var lobby = Room;
            if (lobby?.CanStart != true) return;
            if ((YutArena.Common.GameMode)lobby.settings.gameMode == YutArena.Common.GameMode.KillTheKing)
            {
                lobbyMessage.text = "킬 더 킹은 현재 온라인에서 지원하지 않습니다. 클래식 또는 이스케이프를 선택해 주세요.";
                return;
            }
            var map = (MapType)lobby.settings.mapType;
            if (map == MapType.Random) map = (MapType)UnityEngine.Random.Range((int)MapType.Basic, (int)MapType.Korean + 1);
            string id = Guid.NewGuid().ToString("N");
            transport.CloseAdmission();
            service.SendMatch(new OnlineMatchPacket
            {
                kind = OnlineMatchKind.StartPick, matchId = id, a = (int)map, payload = JsonUtility.ToJson(lobby)
            });
            EnterPick(lobby, id, map);
        }

        private void ReceiveMatch(int sender, OnlineMatchPacket packet)
        {
            if (match != null) { match.Receive(sender, packet); return; }
            if (!service.IsHost && screen == Screen.Lobby &&
                packet.kind == OnlineMatchKind.StartPick && Guid.TryParseExact(packet.matchId, "N", out _) &&
                packet.a >= (int)MapType.Basic && packet.a <= (int)MapType.Korean)
            {
                var lobby = JsonUtility.FromJson<OnlineLobbySnapshot>(packet.payload);
                if (lobby?.CanStart != true) return;
                LobbyRules.ValidateSnapshot(lobby, service.Lobby?.sessionId);
                if (!lobby.players.Any(p => p.connectionId == service.LocalPlayerId)) return;
                EnterPick(lobby, packet.matchId, (MapType)packet.a);
            }
        }

        private void EnterPick(OnlineLobbySnapshot lobby, string id, MapType map)
        {
            match = new OnlineMatchSession(service, lobby, id, map);
            match.Ended += reason => matchEnd ??= reason;
            GameStartSettingsHolder.Current = match.Settings;
            DontDestroyOnLoad(gameObject);
            Show(Screen.Closed);
            enterPick = true;
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (match != null && (scene.name == "StartScene" || scene.name == "LocalLobbyScene"))
                match.Leave();
        }

        private void CopyCode(bool invitation)
        {
            var code = service.Lobby?.sessionId;
            if (string.IsNullOrEmpty(code)) return;
            GUIUtility.systemCopyBuffer = code;
            lobbyMessage.text = invitation ? "방 코드를 복사했습니다. 친구에게 보내 주세요." : "방 코드를 복사했습니다.";
        }

        private void LeaveRoom()
        {
            if (service.IsHost)
            {
                BackToTitle();
                return;
            }

            Run(async token =>
            {
                await service.LeaveAsync();
                Show(Screen.List);
                await service.BrowseRoomsAsync(token);
            }, listMessage);
        }

        private void ReportServiceError(OnlineServiceException error)
        {
            if (destroyed || closing || operation != null || screen != Screen.Lobby) return;
            if (error.Code == OnlineErrorCode.Disconnected)
            {
                listMessage.text = "대기실 연결이 종료됐습니다. " + error.Message;
                Show(Screen.List);
                BrowseAgain();
            }
            else lobbyMessage.text = error.Message;
        }

        private async void OnDestroy()
        {
            destroyed = true;
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            match?.Dispose();
            if (service == null) return;
            service.MatchReceived -= ReceiveMatch;
            service.RoomsChanged -= RenderRooms;
            service.LobbyChanged -= RenderLobby;
            service.Error -= ReportServiceError;
            if (operation != null) operation.Cancel();
            else await service.DisposeAsync();
        }
    }
}
