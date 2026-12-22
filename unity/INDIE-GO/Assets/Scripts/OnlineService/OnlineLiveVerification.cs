#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using YutArena.Common;
using YutArena.InGame;
using YutArena.Managers;
using YutArena.Managers.GameProgress;
using YutArena.UI;
using YutArena.UI.CharacterScene;
using Object = UnityEngine.Object;

namespace YutArena.Online
{
    // Explicitly opt-in, private Photon integration test. All participants run the same build.
    internal sealed class OnlineLiveVerification
    {
        private readonly string role, directory;
        private readonly GameMode mode;
        private readonly bool verifySkills, swapSkills;
        private OnlinePreGameView view;
        private bool encryptionReported;
        private static bool started;
        private OnlineLiveVerification(string role, string directory, GameMode mode, bool verifySkills, bool swapSkills)
        {
            this.role = role;
            this.directory = directory;
            this.mode = mode;
            this.verifySkills = verifySkills;
            this.swapSkills = swapSkills;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            var args = Environment.GetCommandLineArgs();
            int flag = Array.IndexOf(args, "-onlineLiveQa");
            if (flag < 0 || args.Length <= flag + 2) return;
            int modeFlag = Array.IndexOf(args, "-onlineLiveQaMode");
            var mode = GameMode.Escape;
            if (modeFlag >= 0 && (args.Length <= modeFlag + 1 || !Enum.TryParse(args[modeFlag + 1], out mode) ||
                !Enum.IsDefined(typeof(GameMode), mode))) throw new ArgumentException("Invalid live QA mode");
            bool verifySkills = Array.IndexOf(args, "-onlineLiveQaSkills") >= 0;
            bool swapSkills = Array.IndexOf(args, "-onlineLiveQaSwapSkills") >= 0;
            if (verifySkills && mode == GameMode.Classic) throw new ArgumentException("Classic disables skills");
            var run = new OnlineLiveVerification(args[flag + 1], args[flag + 2], mode, verifySkills, swapSkills);
            OnlinePreGameEntry.TitleReady += run.Begin;
        }

        private async void Begin(Func<OnlinePreGameView> factory)
        {
            if (started) return;
            started = true;
            int exit = 1;
            try
            {
                view = factory();
                Require(view != null, "Title online view");
                if (role == "host") await Host();
                else if (role == "kick" || role == "guest") await Guest();
                else throw new InvalidOperationException("Unknown live QA role");
                Report("complete");
                exit = 0;
            }
            catch (Exception error)
            {
                File.WriteAllText(PathFor(role + ".fail"), error.ToString());
                Debug.LogError("[LiveQA] " + role + " " + error);
            }
            finally
            {
                try
                {
                    var service = view != null ? Field<OnlineLobbyService>(view, "service") : null;
                    if (service != null && view.Room != null) await service.LeaveAsync();
                }
                catch (Exception error) { Debug.LogWarning("[LiveQA] room cleanup: " + error.Message); }
                if (exit == 0) Mark(role + ".done");
                Application.Quit(exit);
            }
        }

        private string PathFor(string name) => Path.Combine(directory, name);
        private void Mark(string name, string value = "ok") => File.WriteAllText(PathFor(name), value);
        private void Report(string message)
        {
            Debug.Log("[LiveQA] " + role + " " + message);
            File.AppendAllText(PathFor(role + ".report"), message + Environment.NewLine);
        }
        private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        private static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
        private async Task Wait(Func<bool> condition, string message, double seconds = 60)
        {
            double end = Time.realtimeSinceStartupAsDouble + seconds;
            while (!condition())
            {
                if (Time.realtimeSinceStartupAsDouble >= end) throw new TimeoutException(message);
                await Task.Delay(150, Application.exitCancellationToken);
            }
        }
        private Task WaitFile(string name, double seconds = 60) => Wait(() => File.Exists(PathFor(name)), name, seconds);
        private Task WaitLobby() => Wait(() => view != null && view.IsLobbyReady && view.Room != null, "Lobby scene and registration", 90);
        private LobbySceneUIController Lobby() => Object.FindFirstObjectByType<LobbySceneUIController>();
        private Button ReadyButton() => Field<Button>(Lobby(), "onlineReadyButton");
        private void CheckLobby()
        {
            CheckCloudEncryption();
            var snapshot = view.Room;
            Require(snapshot.settings.gameMode == (int)mode, "Lobby mode mismatch");
            Require(snapshot.settings.pieceCountPerPlayer == (mode == GameMode.Classic ? GameRuleDefine.DefaultPieceCountPerPlayer : 3), "Lobby piece count mismatch");
            Require(snapshot.settings.maxTurnCount == (mode == GameMode.Classic ? 0 : 10), "Lobby turn limit mismatch");
            if (mode == GameMode.KillTheKing)
                Require(snapshot.settings.killTheKingStartHp == 5, "Lobby start HP mismatch");
            var details = Object.FindFirstObjectByType<OnlineLobbyDetails>();
            Require(Field<TMP_Text>(details, "roomCode").text == snapshot.sessionId, "Lobby room code mismatch");
            var statuses = Field<TMP_Text[]>(Lobby(), "onlinePlayerStatus");
            foreach (var p in snapshot.players.Where(p => p.isRegistered))
            {
                string text = statuses[p.slot - 1].text;
                Require(text.Contains(p.nickname) && text.Contains(p.inputDevice == OnlineInputDevice.Gamepad ? "게임패드" : "키보드"), "Lobby nickname/device mismatch");
                Require(text.Contains(p.isHost ? "방장" : p.isReady ? "준비 완료" : "준비 대기"), "Lobby readiness mismatch");
            }
        }

        private void CheckCloudEncryption()
        {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
            var transport = Field<PhotonFusionTransport>(view, "transport");
            var runner = Field<Fusion.NetworkRunner>(transport, "runner");
            var cloud = Field<object>(runner, "_cloudServices");
            var communicator = Field<object>(cloud, "_communicator");
            const BindingFlags properties = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var client = (global::Photon.Realtime.RealtimeClient)communicator.GetType().GetProperty("Client", properties).GetValue(communicator);
            var peer = client.RealtimePeer;
            var enet = Field<object>(peer, "peerBase");
            bool isEncrypted = (bool)enet.GetType().GetProperty("DatagramEncryptedConnection", properties).GetValue(enet);
            bool cloudEncrypted = (bool)cloud.GetType().GetProperty("IsEncryptionEnabled", properties).GetValue(cloud);
            Require(client.EncryptionMode == global::Photon.Realtime.EncryptionMode.DatagramEncryptionGCM &&
                peer.TransportProtocol == global::Photon.Client.ConnectionProtocol.Udp &&
                typeof(ExitGames.Client.Photon.Encryption.DatagramEncryptorNative).IsAssignableFrom(peer.EncryptorType) &&
                isEncrypted && cloudEncrypted, "Photon Cloud GCM datagram encryption was not established");
            Require(runner.IsServer
                ? runner.ActivePlayers.Where(player => player != runner.LocalPlayer).All(player => runner.GetPlayerConnectionType(player) == Fusion.ConnectionType.Relayed)
                : runner.CurrentConnectionType == Fusion.ConnectionType.Relayed, "Encrypted gameplay was not relayed through Photon Cloud");
            if (!encryptionReported)
            {
                encryptionReported = true;
                int version = ExitGames.Client.Photon.Encryption.DatagramEncryptorNative.egdatagramEncryptorGetPluginVersion();
                Report($"Actual Photon Cloud UDP datagrams encrypted (GCM), native encryptor version 0x{version:X8}; gameplay relayed");
            }
#endif
        }

        private async Task Host()
        {
            var settings = LobbyRules.DefaultSettings(2);
            settings.gameMode = (int)mode;
            settings.mapType = (int)MapType.Basic;
            settings.targetEscapeCount = verifySkills ? 10 : 2;
            settings.maxTurnCount = 10;
            settings.pieceCountPerPlayer = 3;
            if (verifySkills) settings.turnTimeSeconds = 60;
            if (mode == GameMode.KillTheKing) settings.killTheKingStartHp = 5;
            string password = Guid.NewGuid().ToString("N").Substring(0, 16);
            await view.HostRoomAsync(new CreateOnlineRoom { RoomName = "[QA] private " + Guid.NewGuid().ToString("N").Substring(0, 8),
                Nickname = "QA-HOST", IsVisible = false, Password = password, Settings = settings }, Application.exitCancellationToken);
            await WaitLobby();
            string temporary = PathFor("room.tmp");
            File.WriteAllLines(temporary, new[] { view.Room.sessionId, password });
            File.Move(temporary, PathFor("room.txt"));
            Report("Photon private room created and lobby loaded");
            await Wait(() => view.Room.players.Any(p => p.nickname == "QA-KICK" && p.isRegistered && p.isReady && p.inputDevice == OnlineInputDevice.Gamepad), "Kick target ready/device synchronization", 90);
            await WaitFile("kick.ready");
            CheckLobby();
            var target = view.Room.players.Single(p => p.nickname == "QA-KICK");
            var kick = Field<Button[]>(Lobby(), "onlineKickButtons")[target.slot - 1];
            Require(kick.gameObject.activeSelf && kick.interactable, "Host target kick button unavailable");
            kick.onClick.Invoke();
            await Wait(() => view.Room?.players.Length == 1 && view.Room.players[0].isHost, "Host roster after kick");
            await WaitFile("kick.disconnected", 60);
            Require(view.Room?.players.Length == 1 && view.Room.players[0].isHost, "Host connection lost after kick");
            Report("Host kick removed remote connection; room remains with host");
            Mark("kick-confirmed");
            await Wait(() => view.Room?.CanStart == true && view.Room.players.Any(p => p.nickname == "QA-GUEST"), "Replacement guest ready", 90);
            CheckLobby();
            await WaitFile("guest.ready");
            var start = Field<Button>(Lobby(), "startGameButton");
            Require(start.interactable, "Host start button unavailable");
            start.onClick.Invoke();
            await PlayMatch();
        }

        private async Task Guest()
        {
            await WaitFile("room.txt", 120);
            if (role == "guest") await WaitFile("kick-confirmed", 150);
            var room = File.ReadAllLines(PathFor("room.txt"));
            await view.JoinRoomAsync(room[0], role == "kick" ? "QA-KICK" : "QA-GUEST", room[1], Application.exitCancellationToken);
            await WaitLobby();
            CheckLobby();
            Require(Field<Button[]>(Lobby(), "onlineKickButtons").All(b => !b.gameObject.activeSelf), "Guest kick controls visible");
            if (role == "kick")
            {
                Field<Button>(Lobby(), "sharedInputRightButton").onClick.Invoke();
                await Wait(() => view.Room.players.Any(p => p.nickname == "QA-KICK" && p.inputDevice == OnlineInputDevice.Gamepad), "Gamepad selection");
            }
            ReadyButton().onClick.Invoke();
            await Wait(() => view.Room != null && view.Room.players.Any(p => p.nickname == (role == "kick" ? "QA-KICK" : "QA-GUEST") && p.isReady), "Ready confirmed");
            CheckLobby();
            Report("Actual room joined, ready and input device synchronized, guest kick hidden");
            Mark(role + ".ready");
            if (role == "kick")
            {
                await Wait(() => view.Room == null && SceneManager.GetActiveScene().name == "StartScene", "Expelled client returned to title/room list", 60);
                Report("Expelled client disconnected from the actual room and returned to title");
                Mark("kick.disconnected");
                return;
            }
            await PlayMatch();
        }

        private async Task PlayMatch()
        {
            string sessionId = view.Room.sessionId;
            await Wait(() => OnlineMatchSession.Current?.CanSelect == true && SceneManager.GetActiveScene().name == "ChampionPickScene", "Champion pick barrier", 90);
            var match = OnlineMatchSession.Current;
            var selector = Object.FindFirstObjectByType<CharacterSelectController>();
            var characters = Field<List<CharacterData>>(selector, "runtimeCharacters").Where(c => c.active_Icon != null && c.pieceImage != null && c.HasActiveSkill && c.active_SkillPointCost > 0).ToArray();
            var chosen = verifySkills
                ? characters.Single(character => character.char_ID == (swapSkills ? 2 - match.LocalSlot : match.LocalSlot - 1))
                : characters[match.LocalSlot - 1];
            // Use two different choices and the existing host-confirmed character selection flow.
            match.ConfirmPickAndReady(chosen.char_ID);
            await Wait(() => match.Board != null && SceneManager.GetActiveScene().name == "InGameScene" && match.Board.Actor > 0, "All players ready for actual in-game board", 100);
            Require(match.Settings.gameMode == mode, "Incorrect gameplay mode");
            Report("In-game " + mode + " with selected character " + chosen.char_ID + ", slot " + match.LocalSlot);
            var players = Object.FindFirstObjectByType<PlayerManager>();
            var turns = Object.FindFirstObjectByType<TestTurnManager>();
            var game = Object.FindFirstObjectByType<TestGameManager>();
            var win = Object.FindFirstObjectByType<TestWinConditionManager>();
            GameResultData outcome = null;
            game.OnGameEnded += value => outcome = value;
            var hud = Object.FindFirstObjectByType<InGameUIManager>();
            var skillButton = Object.FindFirstObjectByType<ActiveSkillButtonController>();
            var bot = new OnlineDebugHost();
            var verifiedSkills = new HashSet<int>();
            bool checkedOwn = false, checkedObserver = false, unequalWaiting = false, unequalSp = false;
            var lastState = "";
            var failure = "";
            int failures = 0, throws = 0;
            double nextAction = 0, deadline = Time.realtimeSinceStartupAsDouble + 480;
            while (!match.Board.Finished)
            {
                if (Time.realtimeSinceStartupAsDouble > deadline) throw new TimeoutException("Online gameplay did not finish");
                Require(OnlineMatchSession.Current == match, "Match disconnected during gameplay");
                var board = match.Board;
                if (!board.IsPresenting && board.Actor > 0 && turns.CurrentTurn.currentPlayer != PlayerSlot.None &&
                    (turns.CurrentTurn.currentPhase == TurnPhase.WaitAction || turns.CurrentTurn.currentPhase == TurnPhase.WaitThrow))
                {
                    var own = players.ActivePlayers[(int)match.LocalCharacter - 1];
                    var other = players.ActivePlayers.First(p => p.PlayerId != own.PlayerId);
                    int waiting = own.RuntimeData.Pieces.Count(p => p.State == PieceState.Waiting);
                    int points = CharacterSkillRegistry.GetSkillPoints(own.PlayerId);
                    int max = CharacterSkillRegistry.GetMaxSkillPoints(own.PlayerId);
                    int otherWaiting = other.RuntimeData.Pieces.Count(p => p.State == PieceState.Waiting);
                    int otherSp = CharacterSkillRegistry.GetSkillPoints(other.PlayerId);
                    var buttons = Field<List<Button>>(hud, "commonPieceButtons");
                    var icon = Field<Image>(hud, "activeSkillImage");
                    var theme = Field<InGameHUDTheme>(hud, "theme");
                    var sp = Field<List<Image>>(hud, "spImages").Where(i => i.gameObject.activeSelf).ToArray();
                    int filled = sp.Count(i => i.sprite == theme.skillPointFilled && i.color == Color.white);
                    bool myTurn = board.Actor == match.LocalSlot;
                    bool skillsEnabled = CharacterSkillRegistry.AreSkillsEnabled;
                    var skillControl = Field<Button>(skillButton, "skillButton");
                    var otherPanel = Field<InGamePlayerPanelView[]>(hud, "playerPanels")[other.PlayerId - 1];
                    bool otherPersonalHidden = !Field<GameObject>(otherPanel, "skillRoot").activeSelf &&
                        Field<List<Image>>(otherPanel, "availablePieceImages").All(i => !i.gameObject.activeSelf);
                    bool skillCorrect = skillsEnabled
                        ? icon.sprite == own.SelectedCharacter.active_Icon && Field<int>(skillButton, "currentPlayerId") == own.PlayerId
                        : Field<CanvasGroup>(skillButton, "canvasGroup").alpha == 0 && !skillControl.interactable;
                    bool correct = Field<int>(hud, "waitingPlayerId") == own.PlayerId && buttons.Count == waiting &&
                        buttons.All(b => b.gameObject.activeSelf && ((Image)b.targetGraphic).sprite == own.SelectedCharacter.pieceImage) &&
                        skillCorrect && otherPersonalHidden && sp.Length == max && filled == points &&
                        (myTurn || (!match.CanLocalAct && buttons.All(b => !b.interactable) && !skillControl.interactable));
                    string state = $"turn={turns.CurrentTurn.turnNumber} actor={board.Actor} phase={turns.CurrentTurn.currentPhase} HUD owner={own.PlayerId} pieces={waiting} SP={points}/{max} otherPieces={otherWaiting} otherSP={otherSp}";
                    if (correct)
                    {
                        failures = 0;
                        checkedOwn |= myTurn;
                        checkedObserver |= !myTurn;
                        unequalWaiting |= waiting != otherWaiting;
                        unequalSp |= points != otherSp;
                        if (state != lastState) { Report(state); lastState = state; }
                    }
                    else
                    {
                        failure = state + $" displayed owner={Field<int>(hud,"waitingPlayerId")} buttons={buttons.Count} skillOwner={Field<int>(skillButton,"currentPlayerId")} sp={filled}/{sp.Length}";
                        if (++failures >= 8) throw new InvalidOperationException("Persistent personal HUD mismatch: " + failure);
                    }
                    if (verifySkills && !verifiedSkills.Contains(board.Actor))
                    {
                        var caster = players.ActivePlayers[board.Actor - 1];
                        bool readyToCast = myTurn && match.CanLocalAct && skillControl.IsInteractable() &&
                            points == caster.SelectedCharacter.active_SkillPointCost && SkillPhase(caster, turns);
                        if (readyToCast || (!myTurn && File.Exists(PathFor($"skill-{board.Actor}.requested"))))
                        {
                            int actor = board.Actor;
                            await VerifySkillCast(match, players, turns, hud, skillButton, caster);
                            verifiedSkills.Add(actor);
                            nextAction = Time.realtimeSinceStartupAsDouble + 0.75;
                            continue;
                        }
                    }
                    if (match.CanLocalAct && Time.realtimeSinceStartupAsDouble >= nextAction)
                    {
                        nextAction = Time.realtimeSinceStartupAsDouble + 0.75;
                        if (board.CanThrow) { if (board.Request(OnlineMatchKind.Throw)) throws++; }
                        else bot.TryMove(board);
                    }
                }
                await Task.Delay(150, Application.exitCancellationToken);
            }
            Require(checkedOwn && checkedObserver && unequalWaiting && (mode == GameMode.Classic || unequalSp) && throws > 0,
                $"HUD/turn coverage: own={checkedOwn} observer={checkedObserver} different waiting={unequalWaiting} different SP={unequalSp} throws={throws}");
            if (verifySkills) Require(verifiedSkills.Count == 2, "Both actual active skills must be verified before match end");
            await Wait(() => outcome != null && !match.Board.IsPresenting, "Completed board and result presentation", 30);
            Require(outcome.resultType == GameResultType.TeamWin || outcome.resultType == GameResultType.TimeOver, "Unexpected result reason");
            if (mode == GameMode.Classic)
                Require(outcome.resultType == GameResultType.TeamWin && players.ActivePlayers[(int)outcome.winningPlayer - 1].RuntimeData.Pieces.All(p => p.IsFinished), "Classic winner must finish every piece");
            var stateLines = new List<string> { JsonUtility.ToJson(outcome) };
            foreach (var p in players.ActivePlayers)
            {
                stateLines.Add($"{p.PlayerId}: SP={CharacterSkillRegistry.GetSkillPoints(p.PlayerId)} score={win.GetEscapeCount((TeamSlot)p.PlayerId)}");
                foreach (var piece in p.RuntimeData.Pieces)
                    stateLines.Add($"{piece.PieceId}: {piece.State} {piece.CurrentTileId} {piece.StackGroupId}");
            }
            if (mode == GameMode.KillTheKing) stateLines.Add(JsonUtility.ToJson(win.CaptureOnlineKtk()));
            Mark(role + ".state", string.Join("\n", stateLines));
            Report($"Actual match finished ({outcome.resultType}, winner {outcome.winningTeam}); own/opponent turn HUD checks passed, throws={throws}, unequal waiting={unequalWaiting}, unequal SP={unequalSp}");
            Mark(role + ".played");
            string peer = role == "host" ? "guest" : "host";
            await WaitFile(peer + ".played", 30);
            Require(File.ReadAllText(PathFor(role + ".state")) == File.ReadAllText(PathFor(peer + ".state")), "Final board/result differs between host and guest");
            Report("Final board pieces, SP, mode state and result match both clients");
            var result = Object.FindFirstObjectByType<GameEndImageOverlay>();
            Require(result != null, "Result overlay missing");
            result.ReturnToLobby();
            await WaitLobby();
            CheckLobby();
            Require(view.Room.sessionId == sessionId, "Returned to different room");
            Report("Returned to the same online room after result");
            Mark(role + ".returned");
            await WaitFile((role == "host" ? "guest" : "host") + ".returned", 30);
        }

        private static bool SkillPhase(PlayerController caster, TestTurnManager turns)
        {
            var state = turns.CaptureOnlineTurn();
            return caster.SelectedCharacter.char_ID == 0
                ? state.turn.currentPhase == TurnPhase.WaitThrow
                : state.turn.currentPhase == TurnPhase.WaitAction && !state.regular && state.capture == 0 && state.skill == 0;
        }

        private static int MoOrDoCount(PlayerController caster) => caster.RuntimeData.Pieces.Sum(piece =>
            piece.Cc.OwnEffects.Count(effect => effect.Type == CcDefine.MOorDO));

        private static string SkillState(PlayerController caster, PlayerController other, TestTurnManager turns)
        {
            var state = turns.CaptureOnlineTurn();
            return $"turn={state.turn.turnNumber}, phase={state.turn.currentPhase}, actor={state.person}, " +
                $"SP={CharacterSkillRegistry.GetSkillPoints(caster.PlayerId)}, otherSP={CharacterSkillRegistry.GetSkillPoints(other.PlayerId)}, " +
                $"CD={CharacterSkillRegistry.GetRemainingActiveCooldown(caster.PlayerId, caster.SelectedCharacter)}, " +
                $"MOorDO={MoOrDoCount(caster)}, regular={state.regular}, capture={state.capture}, skill={state.skill}";
        }

        private async Task CompareSkillState(string prefix, string state)
        {
            string otherRole = role == "host" ? "guest" : "host";
            Mark(prefix + "." + role, state);
            Mark(prefix + "." + role + ".ready");
            await WaitFile(prefix + "." + otherRole + ".ready", 15);
            Require(File.ReadAllText(PathFor(prefix + "." + otherRole)) == state, "Host/guest skill state mismatch: " + prefix + " " + state);
        }

        private async Task VerifySkillCast(OnlineMatchSession match, PlayerManager players, TestTurnManager turns,
            InGameUIManager hud, ActiveSkillButtonController controller, PlayerController caster)
        {
            string prefix = "skill-" + caster.PlayerId;
            bool local = (int)match.LocalCharacter == caster.PlayerId;
            bool moOrDo = caster.SelectedCharacter.char_ID == 0;
            var other = players.ActivePlayers.Single(player => player.PlayerId != caster.PlayerId);
            var button = Field<Button>(controller, "skillButton");
            int cost = caster.SelectedCharacter.active_SkillPointCost;
            if (local) Mark(prefix + ".requested");
            await Wait(() => !match.Board.IsPresenting && match.Board.Actor == caster.PlayerId &&
                SkillPhase(caster, turns) && CharacterSkillRegistry.GetSkillPoints(caster.PlayerId) == cost, "Skill starting state", 15);
            int startSp = CharacterSkillRegistry.GetSkillPoints(caster.PlayerId);
            int otherSp = CharacterSkillRegistry.GetSkillPoints(other.PlayerId);
            int startSkillThrows = turns.CaptureOnlineTurn().skill;
            Require(MoOrDoCount(caster) == 0 && CharacterSkillRegistry.GetRemainingActiveCooldown(caster.PlayerId, caster.SelectedCharacter) == 0,
                "Skill active before test cast");
            int feedbackCount = 0, noticeCount = 0, spendCount = 0;
            CharacterActiveResult? feedback = null;
            SkillPointChange? spend = null;
            YutResult? roll = null;
            void OnFeedback(CharacterActiveResult result) { feedback = result; feedbackCount++; }
            void OnNotice(TurnNotice notice) { if (notice.type == TurnNoticeType.ExtraThrow && notice.reason == ExtraThrowReason.Skill) noticeCount++; }
            void OnPhase(TurnContext turn) { if (turn.currentPhase == TurnPhase.SaveThrowResult && !roll.HasValue) roll = turn.lastYutResult; }
            void OnSkillPoints(SkillPointChange change)
            {
                if (change.PlayerId == caster.PlayerId && change.Delta < 0) { spend = change; spendCount++; }
            }
            controller.SkillUseCompleted += OnFeedback;
            turns.OnTurnNotice += OnNotice;
            turns.OnTurnPhaseChanged += OnPhase;
            CharacterSkillRegistry.SkillPointChanged += OnSkillPoints;
            try
            {
                await CompareSkillState(prefix + ".before", SkillState(caster, other, turns));
                if (local)
                {
                    Require(button.IsInteractable(), "Actual active skill button is disabled");
                    button.onClick.Invoke();
                }
                await Wait(() =>
                {
                    if (feedback.HasValue) Require(feedback.Value.Succeeded, "Skill rejected: " + feedback.Value.Message);
                    return !match.Board.IsPresenting && (!local || feedback.HasValue) &&
                        CharacterSkillRegistry.GetSkillPoints(caster.PlayerId) == startSp - cost &&
                        CharacterSkillRegistry.GetRemainingActiveCooldown(caster.PlayerId, caster.SelectedCharacter) == caster.SelectedCharacter.active_CooldownTurns &&
                        MoOrDoCount(caster) == (moOrDo ? 1 : 0) &&
                        turns.CaptureOnlineTurn().skill == startSkillThrows + (moOrDo ? 0 : 1) &&
                        (moOrDo || turns.CurrentTurn.currentPhase == TurnPhase.WaitThrow);
                }, "Skill effect/SP/cooldown replicated", 15);
                Require(CharacterSkillRegistry.GetSkillPoints(other.PlayerId) == otherSp && feedbackCount == (local ? 1 : 0) &&
                    noticeCount == (moOrDo ? 0 : 1), "Skill changed wrong player's SP or duplicated feedback/effect");
                Require(spendCount == 1 && spend.HasValue && spend.Value.PreviousPoints == startSp &&
                    spend.Value.CurrentPoints == startSp - cost && spend.Value.Delta == -cost &&
                    spend.Value.Source == SkillPointChangeSource.ActiveSkillSpend, "SP spend event was not synchronized exactly once");
                var theme = Field<InGameHUDTheme>(hud, "theme");
                int filled = Field<List<Image>>(hud, "spImages").Count(image => image.gameObject.activeSelf &&
                    image.sprite == theme.skillPointFilled && image.color == Color.white);
                Require(filled == CharacterSkillRegistry.GetSkillPoints((int)match.LocalCharacter), "Personal SP HUD did not update after cast");
                string after = SkillState(caster, other, turns);
                await CompareSkillState(prefix + ".after", after);
                Report($"Skill P{caster.PlayerId} character={caster.SelectedCharacter.char_ID} cast via HUD; {startSp}->{startSp - cost} SP, ActiveSkillSpend once, {after}");
                if (local) await Wait(() => match.Board.Request(OnlineMatchKind.Throw), "Throw consuming active skill", 10);
                await Wait(() => roll.HasValue && !match.Board.IsPresenting && MoOrDoCount(caster) == 0 &&
                    turns.CaptureOnlineTurn().skill == 0, "Active skill throw resolved on both clients", 20);
                if (moOrDo) Require(roll == YutResult.Do || roll == YutResult.Mo, "MOorDO produced invalid throw: " + roll);
                await CompareSkillState(prefix + ".resolved", $"roll={roll}, {SkillState(caster, other, turns)}");
                Report($"Skill P{caster.PlayerId} effect consumed by actual throw ({roll}); result synchronized");
            }
            finally
            {
                controller.SkillUseCompleted -= OnFeedback;
                turns.OnTurnNotice -= OnNotice;
                turns.OnTurnPhaseChanged -= OnPhase;
                CharacterSkillRegistry.SkillPointChanged -= OnSkillPoints;
            }
        }
    }
}
#endif
