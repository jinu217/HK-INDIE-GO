#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using YutArena.Common;
using YutArena.Managers;
using Object = UnityEngine.Object;

namespace YutArena.Online
{
    // Opt-in standalone Fusion host. Nothing in the normal online flow depends on this class.
    internal sealed class OnlineDebugHost
    {
        private const string LaunchArgument = "-onlineDebugHost";
        private const string RoomName = "[DEBUG] 이스케이프 2인";
        private const double GuestSettleSeconds = 2;
        private const double ActionDelaySeconds = 0.85;
        private const double ResultGraceSeconds = 10;
        private int? guestConnection;
        private double startAfter, nextAction;
        private double? resultShownAt;
        private TestTurnManager turns;
        private PlayerManager players;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            if (!Application.isEditor && Array.IndexOf(Environment.GetCommandLineArgs(), LaunchArgument) >= 0)
                OnlinePreGameEntry.TitleReady += RunOnTitle;
        }

        private static async void RunOnTitle(Func<OnlinePreGameView> getView)
        {
            var cancellation = Application.exitCancellationToken;
            try
            {
                var view = getView();
                if (view != null) await new OnlineDebugHost().RunAsync(view, cancellation);
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            catch (Exception error) { Debug.LogException(error); }
        }

        private async Task RunAsync(OnlinePreGameView view, CancellationToken cancellation)
        {
            bool matchSeen = false;
            while (view != null && !cancellation.IsCancellationRequested)
            {
                var match = OnlineMatchSession.Current;
                var now = Time.realtimeSinceStartupAsDouble;
                if (match != null)
                {
                    matchSeen = true;
                    if (match.Board?.Finished == true)
                    {
                        resultShownAt ??= now;
                        bool guestStillConnected = HasGuest(view.Room);
                        if (!guestStillConnected || now - resultShownAt.Value >= ResultGraceSeconds)
                        {
                            // A finished guest keeps its local result screen even after the Runner leaves.
                            match.Leave();
                            return;
                        }
                    }
                    else Tick(match, now);
                }
                else if (matchSeen)
                    return; // The old view is leaving; StartScene will bind a new one.
                else if (view.ConnectionState == OnlineState.InLobby)
                {
                    var lobby = TryGetStartLobby(view.Room, now);
                    if (lobby != null) view.StartMatch(lobby);
                }
                else if (view.ConnectionState == OnlineState.Offline ||
                         view.ConnectionState == OnlineState.BrowsingRooms)
                {
                    try
                    {
                        await view.HostRoomAsync(CreateRoom(), cancellation);
                        guestConnection = null;
                        Debug.Log("[OnlineDebugHost] Public room ready: " + view.Room?.sessionId);
                    }
                    catch (Exception error) when (!cancellation.IsCancellationRequested &&
                        (error is OnlineServiceException || error is OperationCanceledException))
                    {
                        Debug.LogWarning("[OnlineDebugHost] " + error.Message);
                        await Task.Delay(5000, cancellation);
                    }
                }
                await Task.Delay(100, cancellation);
            }
        }

        private static bool HasGuest(OnlineLobbySnapshot lobby) =>
            lobby?.players != null && Array.Exists(lobby.players, player => player.isRegistered && !player.isHost);

        private static CreateOnlineRoom CreateRoom()
        {
            var settings = LobbyRules.DefaultSettings(2);
            settings.gameMode = (int)GameMode.Escape;
            settings.mapType = (int)MapType.Basic;
            return new CreateOnlineRoom
            {
                RoomName = RoomName, Nickname = "DEBUG BOT", IsVisible = true, Settings = settings
            };
        }

        private OnlineLobbySnapshot TryGetStartLobby(OnlineLobbySnapshot lobby, double now)
        {
            if (lobby?.settings == null || lobby.capacity != 2 || lobby.players.Length != 2 ||
                lobby.settings.isTeamMode || lobby.settings.gameMode != (int)GameMode.Escape)
            {
                guestConnection = null;
                return null;
            }
            var guest = Array.Find(lobby.players, player => player.isRegistered && !player.isHost);
            if (guest == null)
            {
                guestConnection = null;
                return null;
            }
            if (guestConnection != guest.connectionId)
            {
                guestConnection = guest.connectionId;
                // Let the other process finish registration and open its waiting-room UI first.
                startAfter = now + GuestSettleSeconds;
            }
            if (now < startAfter) return null;

            // The caller supplied a defensive snapshot. Do not modify the normal lobby readiness rules.
            guest.isReady = true;
            return lobby.CanStart ? lobby : null;
        }

        private void Tick(OnlineMatchSession match, double now)
        {
            if (!match.IsHost) return;
            if (!match.StartedGame)
            {
                if (match.CanSelect && match.Picks[match.LocalSlot - 1] == OnlinePickAuthority.Empty)
                    match.ChangePick(OnlinePickAuthority.Empty, false);
                return;
            }

            var board = match.Board;
            if (board == null || board.Finished || !match.CanLocalAct || now < nextAction) return;
            nextAction = now + ActionDelaySeconds;
            if (board.CanThrow)
            {
                board.Request(OnlineMatchKind.Throw);
                return;
            }
            TryMove(board);
        }

        private void TryMove(OnlineBoardSync board)
        {
            if (turns == null) turns = Object.FindFirstObjectByType<TestTurnManager>();
            if (players == null) players = Object.FindFirstObjectByType<PlayerManager>();
            if (turns == null || players == null || turns.OnlineMovement == null ||
                turns.CurrentTurn.currentPhase != TurnPhase.WaitAction) return;
            if (turns.TryGetPendingForcedMove(out _))
            {
                board.Request(OnlineMatchKind.ForcedMove);
                return;
            }
            int owner = (int)turns.CurrentTurn.currentPlayer;
            if (!players.TryGetPlayer(owner, out var player)) return;
            var moves = new List<(int pieceId, List<YutResult> results)>();
            foreach (var piece in player.RuntimeData.Pieces)
            {
                var results = new List<YutResult>();
                foreach (var roll in turns.PendingResults)
                    if (!results.Contains(roll.result) && turns.CanRequestOnlineMove(piece.PieceId, roll.result) &&
                        CanLand(turns.OnlineMovement, piece, roll))
                        results.Add(roll.result);
                if (results.Count > 0) moves.Add((piece.PieceId, results));
            }
            if (moves.Count == 0) return; // The existing turn rules handle unusable results and timeout.
            var move = DrawMove(moves);
            board.Request(OnlineMatchKind.Move, move.pieceId, (int)move.result);
        }

        // Match the actual player navigation's move preview, including passive move modifiers.
        private static bool CanLand(PieceMovementManager movement,
            PlayerRuntimeData.PieceRuntimeData piece, YutArena.Managers.GameProgress.YutThrowData roll)
        {
            if (roll.result == YutResult.BackDo && piece.State != PieceState.InBoard) return false;
            int count = YutResultRule.GetMoveCount(roll.result);
            if (CharacterSkillRegistry.AreSkillsEnabled &&
                CharacterSkillRegistry.TryGet(piece.OwnerPlayerId, piece.PieceId, out var status))
                count = status.PreviewMoveCount(count, roll);
            else if (piece.Cc.Get(YutArena.InGame.CcDefine.Move_scale) is var scale && scale != null)
                count *= scale.Value;
            return movement.TryPreviewLanding(piece.OwnerPlayerId, piece.PieceId, count, out _, out _);
        }

        private static (int pieceId, YutResult result) DrawMove(List<(int pieceId, List<YutResult> results)> moves)
        {
            // Pick the piece uniformly, then its legal result; don't favor pieces with more results.
            var pick = moves[UnityEngine.Random.Range(0, moves.Count)];
            return (pick.pieceId, pick.results[UnityEngine.Random.Range(0, pick.results.Count)]);
        }
    }
}
#endif
