using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using YutArena.Common;
using YutArena.Managers;

namespace YutArena.Online
{
    // Application state for one match. Connection ownership remains in OnlinePreGameView.
    internal sealed class OnlineMatchSession : IDisposable
    {
        internal static OnlineMatchSession Current { get; private set; }
        internal readonly GameStartSettings Settings;
        internal readonly int LocalSlot;
        internal readonly string[] Names;
        internal readonly bool IsHost;
        internal int[] Picks { get; private set; }
        internal bool StartedGame { get; private set; }
        internal float PickSeconds => Mathf.Max(0f, (float)(pickUntil - Time.realtimeSinceStartupAsDouble));
        internal bool CanSelect => !StartedGame && pickOpen;
        internal bool CanLocalAct => Board != null && Board.Actor == LocalSlot &&
            !YutArena.UI.SettingsPanel.IsBlockingInput;
        internal bool CanLocalThrow => CanLocalAct && Board.CanThrow;
        internal string PickFeedback { get; private set; }
        internal OnlineBoardSync Board { get; private set; }
        internal bool ExecutingAuthority { get; private set; }
        internal event Action<string> Ended;

        private readonly OnlineLobbyService service;
        private readonly Dictionary<int, int> slots;
        private readonly HashSet<int> ready = new HashSet<int>();
        private readonly string id;
        private readonly int lobbyRevision;
        private OnlinePickAuthority pickAuthority;
        private double deadline;
        private double pickUntil;
        private double allPickedUntil;
        private double nextPickTick;
        private bool pickOpen;
        private float pickDuration;
        private int pickRevision;
        private bool disposed;
        private bool ending;

        internal OnlineMatchSession(OnlineLobbyService service, OnlineLobbySnapshot lobby, string id, MapType map)
        {
            this.service = service;
            this.id = id;
            lobbyRevision = lobby.revision;
            IsHost = service.IsHost;
            Settings = lobby.ToGameStartSettings();
            Settings.mapType = map;
            slots = lobby.players.ToDictionary(p => p.connectionId, p => p.slot);
            LocalSlot = slots[service.LocalPlayerId];
            Names = lobby.players.OrderBy(p => p.slot).Select(p => p.nickname).ToArray();
            Picks = Enumerable.Repeat(OnlinePickAuthority.Empty, Names.Length).ToArray();
            deadline = Time.realtimeSinceStartupAsDouble + 60;
            Current = this;
            service.LobbyChanged += OnLobbyChanged;
        }

        private void OnLobbyChanged(OnlineLobbySnapshot lobby)
        {
            if (Board?.Finished == true) return;
            if (lobby == null || (lobby.revision >= lobbyRevision &&
                slots.Keys.Any(id => !lobby.players.Any(p => p.isRegistered && p.connectionId == id))))
                End("참가자와 연결이 끊겨 경기를 종료했습니다.");
        }

        internal void AttachPick(IEnumerable<int> catalog, float seconds)
        {
            if (IsHost)
            {
                try { pickAuthority = new OnlinePickAuthority(Settings, catalog); }
                catch (ArgumentException e) { End(e.Message); return; }
                pickDuration = seconds;
            }
            SendRequest(OnlineMatchKind.PickReady);
        }

        internal void ChangePick(int character, bool unlock) =>
            SendRequest(unlock ? OnlineMatchKind.Unpick : OnlineMatchKind.Pick, character);

        internal void AttachGame(TestGameManager game, TestTurnManager turns, PlayerManager players,
            TestWinConditionManager win)
        {
            if (Board != null || disposed) return;
            Board = new OnlineBoardSync(this, game, turns, players, win);
            SendRequest(OnlineMatchKind.GameReady);
        }

        internal void Tick()
        {
            if (disposed || ending) return;
            double now = Time.realtimeSinceStartupAsDouble;
            if (deadline > 0 && now >= deadline)
            {
                End("일부 참가자가 로딩을 완료하지 않아 경기를 종료했습니다.");
                return;
            }
            if (!IsHost) return;
            if (!StartedGame && pickAuthority != null)
            {
                if (!pickOpen && ready.Count == slots.Count)
                {
                    pickOpen = true;
                    deadline = 0;
                    pickUntil = now + pickDuration;
                    BroadcastPick(OnlineMatchKind.PickState);
                }
                if (!pickOpen) return;
                if (now >= pickUntil || (allPickedUntil > 0 && now >= allPickedUntil))
                {
                    pickAuthority.Fill(Draw);
                    StartedGame = true;
                    pickOpen = false;
                    ready.Clear();
                    deadline = now + 90;
                    BroadcastPick(OnlineMatchKind.StartGame);
                }
                else if (now >= nextPickTick) BroadcastPick(OnlineMatchKind.PickState);
                return;
            }
            if (Board == null || ready.Count != slots.Count) return;
            if (deadline > 0)
            {
                deadline = 0;
                Board.Start();
            }
            Board.Tick(now);
        }

        private static int Draw(int count) => UnityEngine.Random.Range(0, count);

        private void BroadcastPick(OnlineMatchKind kind)
        {
            Picks = pickAuthority.Snapshot();
            nextPickTick = Time.realtimeSinceStartupAsDouble + 1;
            Broadcast(new OnlineMatchPacket
            {
                kind = kind, revision = ++pickRevision,
                a = Mathf.CeilToInt(allPickedUntil > 0
                    ? Mathf.Min(PickSeconds, (float)(allPickedUntil - Time.realtimeSinceStartupAsDouble)) : PickSeconds),
                payload = string.Join(",", Picks)
            });
        }

        internal void Receive(int connection, OnlineMatchPacket packet)
        {
            if (disposed || ending || packet.matchId != id) return;
            if (IsHost)
            {
                if (!slots.TryGetValue(connection, out int slot)) return;
                if (packet.kind == OnlineMatchKind.PickReady && !StartedGame) ready.Add(slot);
                else if (packet.kind == OnlineMatchKind.GameReady && StartedGame) ready.Add(slot);
                else if (packet.kind == OnlineMatchKind.End) End("참가자가 경기를 나갔습니다.");
                else if (!StartedGame && pickOpen &&
                    (packet.kind == OnlineMatchKind.Pick || packet.kind == OnlineMatchKind.Unpick))
                {
                    if (pickAuthority.Change(slot, packet.a, packet.kind == OnlineMatchKind.Unpick, Draw))
                    {
                        allPickedUntil = pickAuthority.AllPicked ? Time.realtimeSinceStartupAsDouble + 5 : 0;
                        BroadcastPick(OnlineMatchKind.PickState);
                        Reply(connection, null);
                    }
                    else Reply(connection, "선택할 수 없는 캐릭터입니다. 팀원의 확정 상태를 확인해 주세요.");
                }
                else if (StartedGame && deadline == 0 && Board != null)
                {
                    ExecutingAuthority = true;
                    try
                    {
                        string feedback = Board.Execute(slot, packet);
                        if (feedback != null) Reply(connection, feedback);
                    }
                    finally { ExecutingAuthority = false; }
                }
                return;
            }
            if (packet.kind == OnlineMatchKind.Feedback)
            {
                ShowFeedback(packet.payload);
                return;
            }
            if (packet.kind == OnlineMatchKind.End)
            {
                End(packet.payload);
                return;
            }
            if (packet.kind == OnlineMatchKind.GameState && StartedGame)
            {
                // The host waits for GameReady from all peers before sending this.
                if (Board != null) { deadline = 0; Board.Receive(packet); }
                return;
            }
            if (StartedGame || packet.revision <= pickRevision ||
                (packet.kind != OnlineMatchKind.PickState && packet.kind != OnlineMatchKind.StartGame)) return;
            var parts = packet.payload?.Split(',');
            if (parts == null || parts.Length != slots.Count) return;
            var result = new int[parts.Length];
            for (int i = 0; i < parts.Length; i++)
                if (!int.TryParse(parts[i], out result[i])) return;
            Picks = result;
            pickRevision = packet.revision;
            pickUntil = Time.realtimeSinceStartupAsDouble + Mathf.Max(0, packet.a);
            StartedGame = packet.kind == OnlineMatchKind.StartGame;
            pickOpen = !StartedGame;
            deadline = StartedGame ? Time.realtimeSinceStartupAsDouble + 90 : 0;
        }

        private void Reply(int connection, string reason)
        {
            if (connection == service.LocalPlayerId) ShowFeedback(reason);
            else service.SendMatchTo(connection, new OnlineMatchPacket
            {
                kind = OnlineMatchKind.Feedback, matchId = id, payload = reason
            });
        }

        private void ShowFeedback(string reason)
        {
            if (!StartedGame) PickFeedback = reason;
            else if (!string.IsNullOrEmpty(reason))
                UnityEngine.Object.FindFirstObjectByType<YutArena.UI.InGameChatController>()?.AddSystemMessage(reason);
        }

        internal void SendRequest(OnlineMatchKind kind, int a = 0) => SendRequest(new OnlineMatchPacket { kind = kind, a = a });

        internal void SendRequest(OnlineMatchPacket packet)
        {
            if (disposed) return;
            packet.matchId = id;
            if (IsHost) Receive(service.LocalPlayerId, packet);
            else service.SendMatch(packet);
        }

        internal void Broadcast(OnlineMatchPacket packet)
        {
            packet.matchId = id;
            service.SendMatch(packet);
        }

        internal void End(string reason)
        {
            if (disposed || ending) return;
            ending = true;
            if (IsHost) Broadcast(new OnlineMatchPacket { kind = OnlineMatchKind.End, payload = reason });
            Ended?.Invoke(string.IsNullOrWhiteSpace(reason) ? "경기가 종료됐습니다." : reason);
        }

        internal void Leave()
        {
            if (Board?.Finished == true)
            {
                Ended?.Invoke("결과 화면을 나갔습니다.");
                return;
            }
            if (!IsHost) SendRequest(OnlineMatchKind.End);
            End("경기에서 나갔습니다.");
        }

        public void Dispose()
        {
            disposed = true;
            service.LobbyChanged -= OnLobbyChanged;
            Board?.Dispose();
            if (ReferenceEquals(Current, this)) Current = null;
        }
    }
}
