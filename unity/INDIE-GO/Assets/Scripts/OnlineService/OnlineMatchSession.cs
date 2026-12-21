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
        internal PlayerSlot LocalCharacter => MatchCompositionRule.GetControlledCharacter(Settings, (PlayerSlot)LocalSlot);
        internal readonly OnlineInputDevice LocalInputDevice;
        internal readonly string[] Names;
        internal readonly bool IsHost;
        internal int[] Picks { get; private set; }
        internal bool StartedGame { get; private set; }
        internal float PickSeconds => Mathf.Max(0f, (float)(pickUntil - Time.realtimeSinceStartupAsDouble));
        internal bool CanSelect => !StartedGame && pickOpen && !pickClosed && (pickReadyMask & localPickOwnerMask) == 0;
        internal bool LocalPickReady => (pickReadyMask & (1 << (LocalSlot - 1))) != 0;
        internal bool IsPickReady(int playerIndex) => (pickReadyMask & (1 << playerIndex)) != 0;
        internal bool CanMarkPickReady => !StartedGame && pickOpen && !LocalPickReady && Picks[LocalSlot - 1] != OnlinePickAuthority.Empty;
        internal bool PickReadyPending => pickReadyDeadline > 0;
        internal int PickReadyCount { get; private set; }
        internal bool PickCountdownActive => pickReadyMask == (1 << Picks.Length) - 1;
        internal float PickCountdownSeconds => Mathf.Max(0, (float)(pickStartAt - Time.realtimeSinceStartupAsDouble));
        internal bool CanLocalAct => Board != null && !Board.IsPresenting && Board.Actor == LocalSlot &&
            !YutArena.UI.SettingsPanel.IsBlockingInput;
        internal bool CanLocalThrow => CanLocalAct && Board.CanThrow;
        internal string PickFeedback { get; private set; }
        internal OnlineBoardSync Board { get; private set; }
        internal bool ExecutingAuthority { get; private set; }
        internal event Action<string> Ended;
        internal event Action ReturningToLobby;
        private bool lobbyReadinessReset;

        private readonly OnlineLobbyService service;
        private readonly Dictionary<int, int> slots;
        private readonly HashSet<int> loadedSlots = new HashSet<int>();
        private readonly string id;
        private readonly int lobbyRevision;
        private readonly int localPickOwnerMask;
        private OnlinePickAuthority pickAuthority;
        private double deadline;
        private double pickUntil;
        private double pickStartAt;
        private double nextPickTick;
        private bool pickOpen;
        private bool pickClosed;
        private double pickReadyDeadline;
        private int? requestedReadyCharacter;
        private float pickDuration;
        private int pickReadyMask;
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
            LocalInputDevice = lobby.players.Single(player => player.slot == LocalSlot).inputDevice;
            localPickOwnerMask = 1 << (LocalSlot - 1);
            if (MatchCompositionRule.UsesSharedTeamCharacter(Settings))
            {
                var localCharacter = LocalCharacter;
                foreach (int slot in slots.Values)
                    if (MatchCompositionRule.GetControlledCharacter(Settings, (PlayerSlot)slot) == localCharacter)
                        localPickOwnerMask |= 1 << (slot - 1);
            }
            Names = lobby.players.OrderBy(p => p.slot).Select(p => p.nickname).ToArray();
            Picks = Enumerable.Repeat(OnlinePickAuthority.Empty, Names.Length).ToArray();
            deadline = Time.realtimeSinceStartupAsDouble + 60;
            Current = this;
            service.LobbyChanged += OnLobbyChanged;
        }

        private void OnLobbyChanged(OnlineLobbySnapshot lobby)
        {
            if (Board?.Finished == true) return;
            if (lobby == null) { End("방장과 연결이 끊겨 경기를 종료했습니다."); return; }
            if (lobby.revision < lobbyRevision) return;
            var missing = slots.Where(slot => !lobby.players.Any(p => p.isRegistered && p.connectionId == slot.Key)).ToArray();
            if (missing.Length == 0) return;
            if (!StartedGame || deadline != 0 || Board == null)
            {
                End("참가자와 연결이 끊겨 경기를 종료했습니다.");
                return;
            }
            if (IsHost)
                foreach (var slot in missing) Board.PlayerLeft(slot.Value);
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

        internal void MarkPickReady()
        {
            if (!CanMarkPickReady || PickReadyPending) return;
            PickFeedback = null;
            pickReadyDeadline = Time.realtimeSinceStartupAsDouble + 5;
            SendRequest(OnlineMatchKind.SetPickReady);
        }

        internal void ConfirmPickAndReady(int character)
        {
            if (!CanSelect || PickReadyPending) return;
            if (CanMarkPickReady && (character == Picks[LocalSlot - 1] || character == OnlinePickAuthority.Empty))
            {
                MarkPickReady();
                return;
            }
            PickFeedback = null;
            requestedReadyCharacter = character;
            pickReadyDeadline = Time.realtimeSinceStartupAsDouble + 5;
            // Keep the existing protocol: Ready is sent only after the host acknowledges the chosen character.
            ChangePick(character, false);
        }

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
            AdvancePickReady(now);
            if (deadline > 0 && now >= deadline)
            {
                End("일부 참가자가 로딩을 완료하지 않아 경기를 종료했습니다.");
                return;
            }
            if (!IsHost)
            {
                Board?.PresentReceivedFrames();
                return;
            }
            if (!StartedGame && pickAuthority != null)
            {
                if (!pickOpen && loadedSlots.Count == slots.Count)
                {
                    pickOpen = true;
                    deadline = 0;
                    pickUntil = now + pickDuration;
                    BroadcastPick(OnlineMatchKind.PickState);
                }
                if (!pickOpen) return;
                if (!pickClosed && now >= pickUntil)
                {
                    // Selection timeout fills missing picks, but never presses Ready for a player.
                    pickClosed = true;
                    pickAuthority.Fill(Draw);
                    BroadcastPick(OnlineMatchKind.PickState);
                }
                if (pickAuthority.CanStart(now))
                {
                    StartedGame = true;
                    pickOpen = false;
                    loadedSlots.Clear();
                    deadline = now + 90;
                    BroadcastPick(OnlineMatchKind.StartGame);
                }
                else if (now >= nextPickTick) BroadcastPick(OnlineMatchKind.PickState);
                return;
            }
            if (Board == null || loadedSlots.Count != slots.Count) return;
            if (deadline > 0)
            {
                deadline = 0;
                Board.Start();
            }
            Board.Tick(now);
            if (Board.Finished && !lobbyReadinessReset && service.Lobby != null)
            {
                lobbyReadinessReset = true;
                service.UpdateRoomSettings(service.Lobby.settings);
            }
        }

        private void AdvancePickReady(double now)
        {
            if (!PickReadyPending) return;
            if (StartedGame || LocalPickReady)
            {
                ClearPickReadyRequest();
                return;
            }
            if (requestedReadyCharacter is int requested &&
                CanMarkPickReady && (requested == Picks[LocalSlot - 1] || requested == OnlinePickAuthority.Empty))
            {
                ClearPickReadyRequest();
                MarkPickReady();
                return;
            }
            if ((pickClosed && requestedReadyCharacter.HasValue) || now >= pickReadyDeadline)
            {
                PickFeedback = pickClosed && requestedReadyCharacter.HasValue
                    ? "선택 시간이 끝났습니다. 현재 챔피언을 확인한 뒤 준비해 주세요."
                    : "준비 상태를 확인하지 못했습니다. 다시 시도해 주세요.";
                ClearPickReadyRequest();
            }
        }

        private void ClearPickReadyRequest()
        {
            requestedReadyCharacter = null;
            pickReadyDeadline = 0;
        }

        private static int Draw(int count) => UnityEngine.Random.Range(0, count);

        private void BroadcastPick(OnlineMatchKind kind)
        {
            Picks = pickAuthority.Snapshot();
            UpdatePickReadyMask(pickAuthority.ReadyMask);
            pickStartAt = pickAuthority.StartAt ?? 0;
            double now = Time.realtimeSinceStartupAsDouble;
            nextPickTick = now + 1;
            Broadcast(new OnlineMatchPacket
            {
                kind = kind, revision = ++pickRevision,
                a = Mathf.CeilToInt(PickSeconds), b = pickReadyMask, c = pickClosed ? 1 : 0,
                d = Mathf.CeilToInt(Mathf.Max(0, (float)(pickStartAt - now)) * 1000),
                payload = string.Join(",", Picks)
            });
        }

        internal void Receive(int connection, OnlineMatchPacket packet)
        {
            if (disposed || ending || packet.matchId != id) return;
            if (IsHost)
            {
                if (!slots.TryGetValue(connection, out int slot)) return;
                if (packet.kind == OnlineMatchKind.PickReady && !StartedGame) loadedSlots.Add(slot);
                else if (packet.kind == OnlineMatchKind.GameReady && StartedGame) loadedSlots.Add(slot);
                else if (packet.kind == OnlineMatchKind.End)
                {
                    if (StartedGame && deadline == 0 && Board != null) Board.PlayerLeft(slot);
                    else End("참가자가 경기를 나갔습니다.");
                }
                else if (!StartedGame && pickOpen && packet.kind == OnlineMatchKind.SetPickReady)
                {
                    if (pickAuthority.MarkReady(slot, Time.realtimeSinceStartupAsDouble))
                    {
                        BroadcastPick(OnlineMatchKind.PickState);
                        Reply(connection, null);
                    }
                    else Reply(connection, "캐릭터 선택이 확정되어야 준비할 수 있습니다.");
                }
                else if (!StartedGame && pickOpen && !pickClosed &&
                    (packet.kind == OnlineMatchKind.Pick || packet.kind == OnlineMatchKind.Unpick))
                {
                    if (pickAuthority.Change(slot, packet.a, packet.kind == OnlineMatchKind.Unpick, Draw))
                    {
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
            int fullMask = (1 << result.Length) - 1;
            if ((packet.b & ~fullMask) != 0 ||
                result.Where((pick, i) => (packet.b & (1 << i)) != 0).Any(pick => pick == OnlinePickAuthority.Empty) ||
                (packet.kind == OnlineMatchKind.StartGame && packet.b != fullMask)) return;
            Picks = result;
            pickRevision = packet.revision;
            UpdatePickReadyMask(packet.b);
            pickClosed = packet.c == 1;
            double receivedAt = Time.realtimeSinceStartupAsDouble;
            pickUntil = receivedAt + Mathf.Max(0, packet.a);
            pickStartAt = receivedAt + Mathf.Clamp(packet.d, 0, (int)(OnlinePickAuthority.StartDelaySeconds * 1000)) / 1000d;
            StartedGame = packet.kind == OnlineMatchKind.StartGame;
            pickOpen = !StartedGame;
            deadline = StartedGame ? Time.realtimeSinceStartupAsDouble + 90 : 0;
        }

        private void UpdatePickReadyMask(int mask)
        {
            pickReadyMask = mask;
            PickReadyCount = 0;
            for (int i = 0; i < Picks.Length; i++)
                if ((mask & (1 << i)) != 0) PickReadyCount++;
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
            if (!StartedGame)
            {
                PickFeedback = reason;
                if (!string.IsNullOrEmpty(reason)) ClearPickReadyRequest();
            }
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

        internal void ReturnToLobby()
        {
            if (Board?.Finished != true || service.State != OnlineState.InLobby || service.Lobby == null) { Leave(); return; }
            if (IsHost) Tick(); // Flush the final result and reset readiness before the board is disposed.
            else service.SetReady(false);
            ReturningToLobby?.Invoke();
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
