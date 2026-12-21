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

        private static OnlineLobbySnapshot Snapshot(RoomSettingsData settings) => new OnlineLobbySnapshot
        {
            sessionId = Guid.NewGuid().ToString("N"), capacity = settings.playerCount, settings = settings,
            players = Enumerable.Range(0, settings.playerCount).Select(i => new OnlineLobbyPlayer
            {
                // Offline service has no connection ID; zero is the synthetic local slot for this test.
                connectionId = i, slot = i + 1, nickname = "P" + (i + 1), isRegistered = true,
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
                lobby.RenderOnline(snapshot, 1, true);
                var hostSettings = lobby.GetCurrentRoomSettingsData();
                Check("Online host retains the local KTK configuration controls", hostSettings.killTheKingStartHp == 8 &&
                    hostSettings.maxTurnCount == 22 && hostSettings.turnTimeSeconds == 40 &&
                    Field<Button>(lobby, "killTheKingHpLeftButton").interactable &&
                    Field<Button>(lobby, "killTheKingRoundsRightButton").interactable && start.interactable);
                lobby.RenderOnline(snapshot, 0, false);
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
            var character = AssetDatabase.FindAssets("t:CharacterData").Select(guid =>
                AssetDatabase.LoadAssetAtPath<CharacterData>(AssetDatabase.GUIDToAssetPath(guid)))
                .First(data => data != null && data.piecePrefab != null && data.active_Icon != null && data.pieceImage != null);
            var settings = LobbyRules.DefaultSettings(2);
            CharacterSelectionResult.Set(new[] { character.char_ID, character.char_ID }, new[] { character, character }, 2);
            try
            {
                players.SetupPlayers(settings.ToGameStartSettings());
                turns.Initialize(settings.ToGameStartSettings());
                turns.CurrentTurn.currentPlayer = PlayerSlot.Player2;
                turns.CurrentTurn.currentPhase = TurnPhase.WaitAction;
                Invoke(hud, "Awake");
                hud.RefreshAll();
                var buttons = Field<List<Button>>(hud, "commonPieceButtons");
                int count = buttons.Count;
                var skill = Field<Image>(hud, "activeSkillImage");
                var image = skill.sprite;
                Check("Local common HUD has waiting pieces and current character skill", count > 0 && image != null && skill.enabled);
                var service = new OnlineLobbyService(new PhotonFusionTransport(() => throw new InvalidOperationException("Offline verification must not create a runner")));
                using (var guest = new OnlineMatchSession(service, Snapshot(settings), "test", MapType.Basic))
                {
                    hud.RefreshAll();
                    Check("Online observer retains the common HUD without action permission", buttons.Count == count &&
                        buttons.All(button => button.gameObject.activeSelf && !button.interactable) && skill.enabled && skill.sprite == image);
                    var skillButton = Find<ActiveSkillButtonController>(scene);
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
            }
            finally { CharacterSelectionResult.Clear(); }
        }
    }
}
#endif
