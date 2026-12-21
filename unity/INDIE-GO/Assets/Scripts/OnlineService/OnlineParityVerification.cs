#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using YutArena.Common;
using YutArena.Managers;
using YutArena.UI;

namespace YutArena.Online
{
    // Batch regression checks on the actual shared scenes; no scene is saved.
    public static class OnlineParityVerification
    {
        public static void RunBatch()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Batch verification only.");
            try
            {
                CheckLobby();
                CheckInGameHud();
                EditorApplication.Exit(0);
            }
            catch (Exception error)
            {
                Debug.LogError("FAIL online UI parity: " + error);
                EditorApplication.Exit(1);
            }
        }

        private static T Field<T>(object target, string name) => (T)target.GetType()
            .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);

        private static void Invoke(object target, string method) => target.GetType()
            .GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, null);

        private static T Find<T>(Scene scene) where T : Component => scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<T>(true)).Single();

        private static void Check(string label, bool passed)
        {
            if (!passed) throw new InvalidOperationException(label);
            Debug.Log("PASS " + label);
        }

        private static OnlineLobbySnapshot Snapshot(RoomSettingsData settings, int localSlot = 1) => new OnlineLobbySnapshot
        {
            sessionId = Guid.NewGuid().ToString("N"), capacity = settings.playerCount, settings = settings,
            players = Enumerable.Range(0, settings.playerCount).Select(i => new OnlineLobbyPlayer
            {
                // Offline service has no connection ID; zero is the synthetic local slot for this test.
                connectionId = i == localSlot - 1 ? 0 : i < localSlot - 1 ? i + 1 : i,
                slot = i + 1, nickname = "P" + (i + 1), isRegistered = true,
                isHost = i == 1, isReady = true, team = settings.isTeamMode ? settings.playerTeams[i] : i + 1
            }).ToArray()
        };

        private static void CheckLobby()
        {
            var scene = EditorSceneManager.OpenScene("Assets/Scenes/LobbyScene.unity", OpenSceneMode.Single);
            var lobby = Find<LobbySceneUIController>(scene);
            Invoke(lobby, "Awake");
            var start = Field<Button>(lobby, "startGameButton");
            var startRect = (RectTransform)start.transform;
            var startPosition = startRect.anchoredPosition;
            var originalLabels = Field<TMP_Text[]>(lobby, "playerTeamValueTexts");
            var originalParents = originalLabels.Select(label => label.transform.parent).ToArray();
            var originalPositions = originalLabels.Select(label => label.rectTransform.anchoredPosition).ToArray();
            var controller = new GameObject("OfflineVerificationRoom").AddComponent<OnlinePreGameView>();
            try
            {
                lobby.BindOnline(controller, Find<LobbyControllerJoinInput>(scene));
                var settings = LobbyRules.DefaultSettings(4);
                settings.gameMode = (int)GameMode.KillTheKing;
                settings.killTheKingStartHp = 8;
                settings.maxTurnCount = 22;
                settings.turnTimeSeconds = 40;
                var snapshot = Snapshot(settings);
                snapshot.players[0].inputDevice = OnlineInputDevice.Gamepad;
                var details = Find<OnlineLobbyDetails>(scene);
                details.Render(snapshot);
                Check("Lobby displays the same authoritative room code", Field<TMP_Text>(details, "roomCode").text == snapshot.sessionId);
                lobby.RenderOnline(snapshot, 1, true);
                var hostSettings = lobby.GetCurrentRoomSettingsData();
                Check("Online host retains the local KTK configuration controls", hostSettings.killTheKingStartHp == 8 &&
                    hostSettings.maxTurnCount == 22 && hostSettings.turnTimeSeconds == 40 &&
                    Field<Button>(lobby, "killTheKingHpLeftButton").interactable &&
                    Field<Button>(lobby, "killTheKingRoundsRightButton").interactable && start.interactable);
                var kicks = Field<Button[]>(lobby, "onlineKickButtons");
                var statuses = Field<TMP_Text[]>(lobby, "onlinePlayerStatus");
                var controllerIcons = Field<Image[]>(Find<LobbyControllerJoinInput>(scene), "playerControllerImages");
                Check("Host kick controls exclude its own seat and show every registered guest", kicks[0].gameObject.activeSelf &&
                    !kicks[1].gameObject.activeSelf && kicks[2].gameObject.activeSelf && kicks[3].gameObject.activeSelf);
                Check("Every participant sees each registered device selection", statuses[0].text.Contains("게임패드") &&
                    statuses[1].text.Contains("키보드") && controllerIcons[0].sprite != controllerIcons[1].sprite);
                var statusRect = statuses[0].rectTransform;
                var kickRect = (RectTransform)kicks[0].transform;
                Check("Temporary kick control is below the additional status without overlap", kickRect.parent == statusRect.parent &&
                    kickRect.anchoredPosition.y + kickRect.sizeDelta.y / 2f < statusRect.anchoredPosition.y - statusRect.sizeDelta.y / 2f);
                var vacant = snapshot.Copy();
                vacant.players = vacant.players.Where(player => player.slot != 4).ToArray();
                lobby.RenderOnline(vacant, 1, true);
                Check("Vacant card has no kick control or device icon", !kicks[3].gameObject.activeSelf && !controllerIcons[3].gameObject.activeSelf);
                lobby.RenderOnline(snapshot, 0, false);
                Check("Guest has no kick controls", kicks.All(button => !button.gameObject.activeSelf));
                var ready = Field<Button>(lobby, "onlineReadyButton");
                var readyRect = (RectTransform)ready.transform;
                Check("Guest ready is beside the original start, with no overlap", ready.gameObject.activeSelf &&
                    ready.interactable && start.gameObject.activeSelf && !start.interactable &&
                    readyRect.parent == startRect.parent && startRect.anchoredPosition == startPosition &&
                    readyRect.anchoredPosition.x - readyRect.sizeDelta.x / 2f > startPosition.x + startRect.sizeDelta.x / 2f);
                Check("Original lobby labels keep their positions; status is additional", originalLabels.Select(label => label.transform.parent).SequenceEqual(originalParents) &&
                    originalLabels.Select(label => label.rectTransform.anchoredPosition).SequenceEqual(originalPositions) &&
                    Field<TMP_Text[]>(lobby, "onlinePlayerStatus").All(label => label != null && label.gameObject.name == "TemporaryOnlinePlayerStatus") &&
                    !Field<Button>(lobby, "killTheKingHpLeftButton").interactable &&
                    Field<Button>(lobby, "playerCountLeftButton").gameObject.activeSelf);
            }
            finally { UnityEngine.Object.DestroyImmediate(controller.gameObject); }
        }

        private static void CheckInGameHud()
        {
            var scene = EditorSceneManager.OpenScene("Assets/Scenes/InGameScene.unity", OpenSceneMode.Single);
            var players = Find<PlayerManager>(scene);
            var turns = Find<TestTurnManager>(scene);
            var hud = Find<InGameUIManager>(scene);
            var own = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Character/Char_Info/CHAR_003_SO.asset"));
            var other = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Character/Char_Info/CHAR_008_SO.asset"));
            own.visualModelPrefab = other.visualModelPrefab = null;
            var settings = LobbyRules.DefaultSettings(2);
            CharacterSelectionResult.Set(new[] { own.char_ID, other.char_ID }, new[] { own, other }, 2);
            try
            {
                players.SetupPlayers(settings.ToGameStartSettings());
                turns.Initialize(settings.ToGameStartSettings());
                turns.CurrentTurn.currentPlayer = PlayerSlot.Player2;
                turns.CurrentTurn.currentPhase = TurnPhase.WaitAction;
                var ownStatus = new GameObject("Own skill test").AddComponent<CHAR_003_Status>();
                ownStatus.transform.SetParent(players.ActivePlayers[0].transform);
                var otherStatus = new GameObject("Other skill test").AddComponent<CHAR_008_Status>();
                otherStatus.transform.SetParent(players.ActivePlayers[1].transform);
                ownStatus.Initialize(own);
                otherStatus.Initialize(other);
                var register = typeof(CharacterStatusBehaviour).GetMethod("TryRegisterRuntime", BindingFlags.Instance | BindingFlags.NonPublic);
                register.Invoke(ownStatus, null);
                register.Invoke(otherStatus, null);
                players.ActivePlayers[1].RuntimeData.Pieces[0].MoveTo(BoardTileId.Outer02);
                CharacterSkillRegistry.ApplyOnlineResources(1, own, 1, 0);
                CharacterSkillRegistry.ApplyOnlineResources(2, other, 0, 0);
                var skillButton = Find<ActiveSkillButtonController>(scene);
                Invoke(skillButton, "Awake");
                var panels = Field<InGamePlayerPanelView[]>(hud, "playerPanels");
                var runtimeField = typeof(InGamePlayerPanelView).GetField("availablePieceRuntimeData", BindingFlags.Instance | BindingFlags.NonPublic);
                for (int i = 0; i < players.ActivePlayers.Count; i++)
                    runtimeField.SetValue(panels[i], players.ActivePlayers[i].RuntimeData);
                Invoke(hud, "Awake");
                Invoke(hud, "OnEnable");
                hud.RefreshAll();
                var buttons = Field<List<Button>>(hud, "commonPieceButtons");
                var skill = Field<Image>(hud, "activeSkillImage");
                var theme = Field<InGameHUDTheme>(hud, "theme");
                var spImages = Field<List<Image>>(hud, "spImages");
                int FilledSp() => spImages.Count(image => image.gameObject.activeSelf && image.sprite == theme.skillPointFilled && image.color == Color.white);
                Check("Local common HUD follows the current player", buttons.Count == 3 && skill.sprite == other.active_Icon &&
                    Field<int>(skillButton, "currentPlayerId") == 2 && FilledSp() == 0);
                var service = new OnlineLobbyService(new PhotonFusionTransport(() => throw new InvalidOperationException("Offline verification must not create a runner")));
                using (var guest = new OnlineMatchSession(service, Snapshot(settings), "test", MapType.Basic))
                {
                    hud.RefreshAll();
                    Check("Online HUD displays the local player's pieces and skill during the opponent turn", buttons.Count == 4 &&
                        buttons.All(button => button.gameObject.activeSelf && !button.interactable && ((Image)button.targetGraphic).sprite == own.pieceImage) &&
                        skill.enabled && skill.sprite == own.active_Icon && Field<int>(skillButton, "currentPlayerId") == 1 &&
                        !Field<Button>(skillButton, "skillButton").interactable);
                    Check("Online SP follows the local player independent of the active turn", FilledSp() == 1 &&
                        spImages.Count(image => image.gameObject.activeSelf) == CharacterSkillRegistry.GetMaxSkillPoints(1));
                    CharacterSkillRegistry.ApplyOnlineResources(2, other, 1, 0);
                    Check("Opponent SP updates cannot change the local SP display", FilledSp() == 1);
                    CharacterSkillRegistry.ApplyOnlineResources(1, own, 0, 0);
                    Check("Local SP changes are displayed even during an opponent turn", FilledSp() == 0);
                    Check("Opponent panel keeps its public status but hides its skill and waiting-piece HUD", panels[1].gameObject.activeSelf &&
                        !Field<bool>(panels[1], "skillsVisible") && Field<List<Image>>(panels[1], "availablePieceImages").All(image => !image.gameObject.activeSelf) &&
                        Field<bool>(panels[0], "skillsVisible"));
                    int completed = 0;
                    skillButton.SkillUseCompleted += result =>
                    {
                        if (result.Succeeded && result.Message == "skill confirmed" && result.EndTurnAfterResolution) completed++;
                    };
                    var skillResult = new OnlineSkillResult { actor = guest.LocalSlot, succeeded = true,
                        message = "skill confirmed", endTurn = true };
                    skillResult = JsonUtility.FromJson<OnlineSkillResult>(JsonUtility.ToJson(skillResult));
                    using (var board = new OnlineBoardSync(guest, Find<TestGameManager>(scene), turns, players, Find<TestWinConditionManager>(scene)))
                    {
                        typeof(OnlineBoardSync).GetMethod("PresentSkill", BindingFlags.Instance | BindingFlags.NonPublic)
                            .Invoke(board, new object[] { skillResult });
                    }
                    Check("Authoritative skill outcome uses the existing local HUD event", completed == 1);
                }
                var shared = LobbyRules.DefaultSettings(4, true);
                shared.playerTeams = new[] { 2, 1, 1, 2 };
                turns.CurrentTurn.currentPlayer = PlayerSlot.Player1;
                using (var participant = new OnlineMatchSession(service, Snapshot(shared, 4), "team", MapType.Basic))
                {
                    int hudPlayer = (int)typeof(InGameUIManager).GetProperty("HudPlayerId", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(hud);
                    Check("Shared-team participant HUD maps P4 to its own blue character", participant.LocalSlot == 4 &&
                        participant.LocalCharacter == PlayerSlot.Player2 && hudPlayer == 2);
                }
            }
            finally
            {
                Invoke(hud, "OnDisable");
                CharacterSelectionResult.Clear();
                UnityEngine.Object.DestroyImmediate(own);
                UnityEngine.Object.DestroyImmediate(other);
            }
        }
    }
}
#endif
