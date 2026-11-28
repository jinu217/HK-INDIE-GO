using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using YutArena.Common;
using YutArena.InGame;
using YutArena.Managers;
using YutArena.Managers.GameProgress;

namespace YutArena.Online
{
    [Serializable]
    internal sealed class OnlineTurnState
    {
        public TurnContext turn;
        public PlayerSlot person;
        public TurnOrderData order;
        public YutThrowData[] pending;
        public bool regular;
        public int capture, skill, seconds;
    }

    [Serializable]
    internal sealed class OnlinePieceState
    {
        public int owner, id, group, leaderOwner, leaderId;
        public BoardTileId tile, previous;
        public PieceState state;
        public CcState[] cc;
    }

    [Serializable]
    internal sealed class OnlineMoveView
    {
        public int player;
        public int[] pieces;
        public BoardTileId[] path;
    }

    [Serializable]
    internal sealed class OnlineBoardState
    {
        public OnlineTurnState turn;
        public OnlinePieceState[] pieces;
        public int[] sp, cooldown, escape;
        public int actor, tieBreaker, actionVersion;
        public bool finished;
        public GameResultData result;
    }

    [Serializable]
    internal sealed class OnlineNotice
    {
        public TurnNoticeType type;
        public PlayerSlot person, character;
        public int count, bonusCount;
        public ExtraThrowReason reason;
        public bool turnEnded, isBackDoNak;

        internal OnlineNotice(TurnNotice n)
        {
            type = n.type; person = n.person; character = n.character; count = n.count;
            bonusCount = n.bonusCount; reason = n.reason; turnEnded = n.turnEnded; isBackDoNak = n.isBackDoNak;
        }

        internal TurnNotice ToNotice() => new TurnNotice
        {
            type = type, person = person, character = character, count = count,
            bonusCount = bonusCount, reason = reason, turnEnded = turnEnded, isBackDoNak = isBackDoNak
        };
    }

    [Serializable]
    internal sealed class OnlineBoardFrame
    {
        public OnlineBoardState board;
        public OnlineMoveView[] moves;
        public YutResult[] throws;
        public OnlineNotice[] notices;
        public string[] skills;
    }

    // Guests install authoritative data, not gameplay events that would reroll or reapply skills.
    internal sealed class OnlineBoardSync : IDisposable
    {
        private readonly OnlineMatchSession match;
        private readonly TestGameManager game;
        private readonly TestTurnManager turns;
        private readonly PlayerManager players;
        private readonly TestWinConditionManager win;
        private readonly PieceMovementManager movement;
        private readonly List<OnlineMoveView> moves = new List<OnlineMoveView>();
        private readonly List<YutResult> throws = new List<YutResult>();
        private readonly List<OnlineNotice> notices = new List<OnlineNotice>();
        private readonly List<string> skills = new List<string>();
        private readonly SortedDictionary<int, OnlineMatchPacket> received = new SortedDictionary<int, OnlineMatchPacket>();
        private GameResultData result;
        private string lastState;
        private OnlineBoardState remote;
        private int stateVersion, actionVersion, pendingAction = -1;
        private double nextSample, requestExpires;
        private bool starting;

        internal OnlineBoardSync(OnlineMatchSession match, TestGameManager game, TestTurnManager turns,
            PlayerManager players, TestWinConditionManager win)
        {
            this.match = match;
            this.game = game;
            this.turns = turns;
            this.players = players;
            this.win = win;
            movement = turns.OnlineMovement;
            if (!match.IsHost) return;
            movement.OnVisualMoveResolved += RecordMove;
            turns.OnTurnPhaseChanged += RecordThrow;
            turns.OnTurnNotice += RecordNotice;
            game.OnGameEnded += RecordResult;
        }

        private int TieBreaker => match.IsHost
            ? win.IsTieBreakerActive && win.TieBreakerPendingPlayers.Count > 0 ? (int)win.TieBreakerPendingPlayers[0] : 0
            : remote?.tieBreaker ?? 0;
        internal int Actor => match.IsHost
            ? TieBreaker != 0 ? TieBreaker : turns.CurrentTurn.isGameEnded || result != null ? 0 : (int)turns.CurrentPerson
            : remote?.actor ?? 0;
        internal bool CanThrow => TieBreaker != 0 || turns.CurrentTurn.currentPhase == TurnPhase.WaitThrow;
        internal bool Finished => match.IsHost ? result != null : remote?.finished == true;
        internal int EscapeScore(TeamSlot team) =>
            (int)team > 0 && (int)team <= (remote?.escape.Length ?? 0) ? remote.escape[(int)team - 1] : 0;

        internal void Start()
        {
            starting = true;
            turns.StartFirstTurn();
            starting = false;
        }

        internal void Tick(double now)
        {
            if (now < nextSample && moves.Count == 0 && throws.Count == 0 && notices.Count == 0) return;
            nextSample = now + 0.2;
            var board = Capture();
            string state = JsonUtility.ToJson(board);
            if (state == lastState && moves.Count == 0 && throws.Count == 0 && notices.Count == 0 && skills.Count == 0) return;
            lastState = state;
            var frame = new OnlineBoardFrame { board = board, moves = moves.ToArray(), throws = throws.ToArray(),
                notices = notices.ToArray(), skills = skills.ToArray() };
            match.Broadcast(new OnlineMatchPacket
            {
                kind = OnlineMatchKind.GameState, revision = ++stateVersion, payload = JsonUtility.ToJson(frame)
            });
            moves.Clear(); throws.Clear(); notices.Clear(); skills.Clear();
        }

        private OnlineBoardState Capture()
        {
            var active = players.ActivePlayers;
            return new OnlineBoardState
            {
                turn = turns.CaptureOnlineTurn(),
                pieces = active.SelectMany(p => p.RuntimeData.Pieces.Select(piece => new OnlinePieceState
                {
                    owner = p.PlayerId, id = piece.PieceId, state = piece.State, tile = piece.CurrentTileId,
                    previous = piece.PreviousTileId, group = piece.StackGroupId, leaderOwner = piece.StackLeaderPlayerId,
                    leaderId = piece.StackLeaderPieceId, cc = piece.Cc.OwnEffects.ToArray()
                })).ToArray(),
                sp = active.Select(p => CharacterSkillRegistry.GetSkillPoints(p.PlayerId)).ToArray(),
                cooldown = active.Select(p => CharacterSkillRegistry.GetRemainingActiveCooldown(p.PlayerId, p.SelectedCharacter)).ToArray(),
                escape = Enumerable.Range(1, active.Count).Select(i => win.GetEscapeCount((TeamSlot)i)).ToArray(),
                actor = Actor, tieBreaker = TieBreaker, actionVersion = actionVersion, finished = result != null, result = result
            };
        }

        internal void Receive(OnlineMatchPacket packet)
        {
            if (packet.revision <= stateVersion) return;
            received[packet.revision] = packet;
            // Distinct Fusion reliable streams can complete at different times.
            while (received.TryGetValue(stateVersion + 1, out var next))
            {
                received.Remove(next.revision);
                Apply(next);
                stateVersion = next.revision;
            }
        }

        private void Apply(OnlineMatchPacket packet)
        {
            var frame = JsonUtility.FromJson<OnlineBoardFrame>(packet.payload);
            if (frame?.board?.turn == null) return;
            remote = frame.board;
            if (pendingAction != remote.actionVersion) pendingAction = -1;
            foreach (var p in remote.pieces)
                players.ActivePlayers[p.owner - 1].RuntimeData.Pieces[p.id].ApplyOnlinePosition(p);
            foreach (var p in remote.pieces)
                if (p.group >= 0)
                    players.ActivePlayers[p.owner - 1].RuntimeData.Pieces[p.id].SetStackGroup(
                        p.group, players.ActivePlayers[p.leaderOwner - 1].RuntimeData.Pieces[p.leaderId]);
            foreach (var p in players.ActivePlayers)
                foreach (var piece in p.RuntimeData.Pieces) CcBoardEffects.RefreshClones(p, piece);
            foreach (var p in players.ActivePlayers)
                CharacterSkillRegistry.ApplyOnlineResources(p.PlayerId, p.SelectedCharacter,
                    remote.sp[p.PlayerId - 1], remote.cooldown[p.PlayerId - 1]);
            turns.ApplyOnlineTurn(remote.turn, frame.throws, frame.notices);
            var visuals = UnityEngine.Object.FindFirstObjectByType<InGamePieceDebugController>();
            if (visuals != null)
                foreach (var move in frame.moves)
                    visuals.PlayOnlineMove(move.player, move.pieces, move.path);
            foreach (var skill in frame.skills) ShowSkill(skill);
            if (remote.finished && remote.result != null && game.Session.phase != GamePhase.Result) game.EndGame(remote.result);
        }

        internal bool Request(OnlineMatchKind kind, int a = 0, int b = 0, int c = 0, int d = 0)
        {
            if (!match.CanLocalAct) return false;
            if (kind == OnlineMatchKind.Throw &&
                (!CanThrow || UnityEngine.Object.FindFirstObjectByType<YutArena.Test.YutThrowManager>()?.IsThrowing == true))
                return false;
            if (!match.IsHost)
            {
                actionVersion = remote.actionVersion;
                if (pendingAction == actionVersion && Time.realtimeSinceStartupAsDouble < requestExpires) return false;
                pendingAction = actionVersion;
                requestExpires = Time.realtimeSinceStartupAsDouble + 2;
            }
            match.SendRequest(new OnlineMatchPacket
            {
                kind = kind, revision = actionVersion, turn = turns.CurrentTurn.turnNumber,
                a = a, b = b, c = c, d = d
            });
            return true;
        }

        internal string Execute(int slot, OnlineMatchPacket packet)
        {
            if (packet.kind != OnlineMatchKind.Throw && packet.kind != OnlineMatchKind.Move &&
                packet.kind != OnlineMatchKind.Skill && packet.kind != OnlineMatchKind.ForcedMove) return null;
            if (slot != Actor || packet.turn != turns.CurrentTurn.turnNumber ||
                packet.revision != actionVersion) return "차례 또는 행동 상태가 바뀌었습니다.";
            int owner = (int)turns.CurrentTurn.currentPlayer;
            var phase = turns.CurrentTurn.currentPhase;
            if (packet.kind != OnlineMatchKind.Throw && TieBreaker != 0) return "동점 판정 중에는 윷만 던질 수 있습니다.";
            actionVersion++;
            nextSample = 0;
            if (packet.kind == OnlineMatchKind.Throw && CanThrow)
            {
                turns.RequestThrow();
            }
            else if (packet.kind == OnlineMatchKind.Move && phase == TurnPhase.WaitAction &&
                Enum.IsDefined(typeof(YutResult), packet.b))
            {
                if (!turns.CanRequestOnlineMove(packet.a, (YutResult)packet.b))
                    return "그 말과 윷 결과로는 이동할 수 없습니다.";
                turns.RequestMovePiece(packet.a, (YutResult)packet.b);
            }
            else if (packet.kind == OnlineMatchKind.ForcedMove && phase == TurnPhase.WaitAction)
            {
                if (!turns.TryGetPendingForcedMove(out _)) return "대기 중인 추가 이동이 없습니다.";
                turns.RequestForcedMove();
            }
            else if (packet.kind == OnlineMatchKind.Skill &&
                (phase == TurnPhase.WaitAction || phase == TurnPhase.WaitThrow) &&
                Enum.IsDefined(typeof(YutResult), packet.d))
            {
                if (CharacterSkillRegistry.CanUseActive(owner, packet.a) &&
                    CharacterSkillRegistry.TryGet(owner, packet.a, out var status) &&
                    (!status.RequiresCasterPieceSelection ||
                     (players.TryGetPlayer(owner, out var player) && player.TryGetPieceData(packet.a, out var piece) &&
                      piece.IsStackLeader && CcEffectService.CanUseSkill(piece) && status.CanSelectAsActiveCaster(piece))) &&
                    (!status.RequiresTargetPieceSelection ||
                     (packet.b > 0 && packet.c >= 0 && status.CanSelectActiveTarget(packet.b, packet.c))))
                {
                    var cast = CharacterSkillRegistry.TryUseActive(new CharacterActiveRequest(owner, packet.a,
                        packet.b, packet.c, (YutResult)packet.d));
                    if (!cast.Succeeded) return "지금은 선택한 스킬을 사용할 수 없습니다.";
                    var character = status.Data;
                    if (character != null && !string.IsNullOrEmpty(character.active_Name))
                        RecordSkill(owner, character.active_Name);
                }
                else return "스킬의 사용 조건 또는 대상이 맞지 않습니다.";
            }
            else return "지금은 해당 행동을 할 수 없습니다.";
            return null;
        }

        private void RecordMove(int player, IReadOnlyList<int> pieces, IReadOnlyList<BoardTileId> path) =>
            moves.Add(new OnlineMoveView { player = player, pieces = pieces.ToArray(), path = path.ToArray() });
        private void RecordThrow(TurnContext turn)
        {
            if (!starting && turn.currentPhase == TurnPhase.SaveThrowResult) throws.Add(turn.lastYutResult);
        }
        private void RecordNotice(TurnNotice notice) => notices.Add(new OnlineNotice(notice));
        private void RecordResult(GameResultData winner) => result = winner;
        private void RecordSkill(int owner, string skill)
        {
            string message = $"{owner}P 캐릭터가 [ {skill} ] 스킬을 사용했습니다.";
            skills.Add(message);
            ShowSkill(message);
        }
        private static void ShowSkill(string message) =>
            UnityEngine.Object.FindFirstObjectByType<YutArena.UI.InGameChatController>()?.AddSystemMessage(message);

        public void Dispose()
        {
            if (!match.IsHost) return;
            movement.OnVisualMoveResolved -= RecordMove;
            turns.OnTurnPhaseChanged -= RecordThrow;
            turns.OnTurnNotice -= RecordNotice;
            game.OnGameEnded -= RecordResult;
        }
    }
}
