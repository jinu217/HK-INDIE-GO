using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using YutArena.Common;
using YutArena.Online;

// Behavioral tests use an in-memory transport. The real adapter is compiled against
// the installed SDK. No Unity objects, scenes or live Photon rooms are created.
internal static class Program
{
    private static async Task<int> Main()
    {
        var tests = new (string name, Func<Task> run)[]
        {
            ("2/3/4-player rules and invalid input", Rules),
            ("Local lobby mode, HP, turn and shared-team settings survive authority and copies", LocalRuleParity),
            ("Construction does not connect", NoAutomaticConnection),
            ("Room lists replace, sort and clear", RoomLists),
            ("Host and client registration synchronize", Registration),
            ("All guests must ready before CanStart", Ready),
            ("Guest settings edits and forged snapshots rejected", Authority),
            ("Ready affects only authenticated sender", SenderIdentity),
            ("Input device syncs per sender without clearing readiness", InputDeviceSync),
            ("Invalid and unregistered input device requests cannot change the lobby", InputDeviceAuthority),
            ("Settings changes reset readiness", SettingsReset),
            ("Both team modes preserve custom game mapping", TeamModes),
            ("Team capacity rejects overbooking", TeamCapacity),
            ("Vacant team presets rebalance on join", TeamVacancy),
            ("Departures keep slots stable; rejoin fills vacancy", LeaveAndRejoin),
            ("Only hosts can kick registered guests; remaining clients and room stay synchronized", KickAuthority),
            ("External copies cannot mutate authority", DefensiveCopies),
            ("Out-of-order snapshots cannot roll back state", RevisionOrdering),
            ("Malformed snapshots cannot replace valid state", InvalidSnapshot),
            ("Unknown protocol and invalid requests rejected", InvalidMessages),
            ("Host loss clears client state", HostLoss),
            ("Connection failures clean up and allow retry", FailureRetry),
            ("Full rooms fail without creating replacement", FullRoom),
            ("Join cancellation removes partially joined player", Cancellation),
            ("Concurrent operations report Busy", ConcurrentOperations),
            ("Join awaits authoritative registration", WaitForRegistration),
            ("Disposal detaches transport events", Disposal),
            ("Subscriber exceptions do not break state", SubscriberExceptions),
            ("Early requests replay after host initialization", EarlyRequests),
            ("Premature readiness cannot register a player", PrematureReady),
            ("Password required, wrong password rejected, correct password admitted", PasswordAdmission),
            ("Unregistered peers receive no lobby snapshots", PrivateSnapshot),
            ("Shared team: only leaders pick and followers mirror", SharedTeamPicks),
            ("Two versus two: duplicate ally pick is rejected", UniqueTeamPicks),
            ("Every player including host must ready; locking in starts one five-second countdown", PickReadyCountdown),
            ("Timed-out picks do not mark players ready; team followers ready individually", PickReadyTeamAndTimeout),
            ("Unregistered and forged match packets are discarded", MatchPacketAuthority)
        };
        int failed = 0;
        foreach (var t in tests)
            try { await t.run(); Console.WriteLine($"PASS {t.name}"); }
            catch (Exception e) { failed++; Console.WriteLine($"FAIL {t.name}: {e}"); }
        Console.WriteLine($"{tests.Length - failed}/{tests.Length} passed. No Unity objects or live rooms created.");
        return failed == 0 ? 0 : 1;
    }
    private static Task Rules()
    {
        foreach (int n in new[] { 2, 3, 4 }) Check(LobbyRules.ValidateSettings(LobbyRules.DefaultSettings(n)).playerCount == n);
        var bad = LobbyRules.DefaultSettings(); bad.playerCount = 5; Throws(() => LobbyRules.ValidateSettings(bad));
        bad = LobbyRules.DefaultSettings(); bad.isTeamMode = true; Throws(() => LobbyRules.ValidateSettings(bad));
        bad = LobbyRules.DefaultSettings(); bad.turnTimeSeconds = 0; Throws(() => LobbyRules.ValidateSettings(bad));
        Throws(() => LobbyRules.Nickname("\n")); Throws(() => LobbyRules.RoomName(new string('x', 41)));
        Check(!new OnlineLobbySnapshot().CanStart); return Task.CompletedTask;
    }

    private static Task LocalRuleParity()
    {
        var classic = LobbyRules.DefaultSettings(4, true);
        classic.gameMode = (int)GameMode.Classic;
        classic.teamMode = TeamMode.TeamMode1;
        classic.maxTurnCount = 0;
        Check(LobbyRules.ValidateSettings(classic).ToGameStartSettings().maxTurnCount == 0);
        var escape = LobbyRules.DefaultSettings(2);
        escape.targetEscapeCount = 9;
        escape.maxTurnCount = 18;
        var escapeSettings = LobbyRules.ValidateSettings(escape).ToGameStartSettings();
        Check(escapeSettings.gameMode == GameMode.Escape && escapeSettings.targetEscapeCount == 9 &&
            escapeSettings.maxTurnCount == 18 && escapeSettings.killTheKingStartHp == 0);
        var ktk = LobbyRules.DefaultSettings(4, true);
        ktk.gameMode = (int)GameMode.KillTheKing;
        ktk.teamMode = TeamMode.TeamMode1;
        ktk.pieceCountPerPlayer = 8;
        ktk.killTheKingStartHp = 17;
        ktk.maxTurnCount = 23;
        ktk.turnTimeSeconds = 50;
        var copy = LobbyRules.CopySettings(LobbyRules.ValidateSettings(ktk)).ToGameStartSettings();
        Check(copy.gameMode == GameMode.KillTheKing && copy.killTheKingStartHp == 17 && copy.maxTurnCount == 23 &&
            copy.pieceCountPerPlayer == 8 && copy.throwTimeSeconds == 50 && copy.actionTimeSeconds == 50);
        ktk.teamMode = TeamMode.TeamMode2;
        Throws(() => LobbyRules.ValidateSettings(ktk));
        ktk.pieceCountPerPlayer = 2;
        Check(LobbyRules.ValidateSettings(ktk).pieceCountPerPlayer == 2);
        var solo = LobbyRules.DefaultSettings(2);
        solo.gameMode = (int)GameMode.KillTheKing;
        solo.killTheKingStartHp = 11;
        Throws(() => LobbyRules.ValidateSettings(solo));
        solo.killTheKingStartHp = 0;
        Check(LobbyRules.ValidateSettings(solo).killTheKingStartHp == 7);
        return Task.CompletedTask;
    }

    private static Task SharedTeamPicks()
    {
        var settings = LobbyRules.DefaultSettings(4, true).ToGameStartSettings();
        settings.teamMode = TeamMode.TeamMode1;
        settings.playerTeams = new[] { 2, 1, 2, 1 };
        var picks = new OnlinePickAuthority(settings, new[] { 101, 102, 103 });
        Check(!picks.Change(3, 103, false, _ => 0));
        Check(!picks.Change(5, 102, false, _ => 0));
        Check(picks.Change(1, 101, false, _ => 0));
        Check(picks.Snapshot().SequenceEqual(new[] { 101, -1, 101, -1 }));
        Check(picks.Change(1, -1, true, _ => 0));
        picks.Fill(n => n - 1);
        Check(picks.AllPicked && picks.Snapshot().SequenceEqual(new[] { 103, 103, 103, 103 }));
        return Task.CompletedTask;
    }

    private static Task UniqueTeamPicks()
    {
        var settings = LobbyRules.DefaultSettings(4, true).ToGameStartSettings();
        settings.teamMode = TeamMode.TeamMode2;
        settings.playerTeams = new[] { 1, 2, 1, 2 };
        var picks = new OnlinePickAuthority(settings, new[] { 101, 102 });
        Check(!picks.Change(1, 999, false, _ => 0));
        Check(picks.Change(1, 101, false, _ => 0));
        Check(picks.Change(2, 101, false, _ => 0));
        Check(!picks.Change(3, 101, false, _ => 0));
        picks.Fill(_ => 0);
        Check(picks.Snapshot().SequenceEqual(new[] { 101, 101, 102, 102 }));
        return Task.CompletedTask;
    }

    private static Task PickReadyCountdown()
    {
        var picks = new OnlinePickAuthority(LobbyRules.DefaultSettings(2).ToGameStartSettings(), new[] { 101, 102 });
        Check(!picks.MarkReady(1, 1));
        Check(picks.Change(1, 101, false, _ => 0) && picks.Change(2, 102, false, _ => 0));
        Check(!picks.CanStart(1000));
        Check(picks.MarkReady(2, 10) && picks.StartAt == null);
        Check(!picks.Change(2, -1, true, _ => 0));
        Check(picks.MarkReady(1, 12) && picks.StartAt == 17 && !picks.CanStart(16.999));
        Check(picks.MarkReady(1, 13) && picks.StartAt == 17);
        Check(!picks.Change(1, -1, true, _ => 0) && picks.ReadyMask == 3);
        Check(picks.CanStart(17));
        return Task.CompletedTask;
    }

    private static Task PickReadyTeamAndTimeout()
    {
        var settings = LobbyRules.DefaultSettings(4, true).ToGameStartSettings();
        settings.teamMode = TeamMode.TeamMode1;
        settings.playerTeams = new[] { 1, 2, 1, 2 };
        var picks = new OnlinePickAuthority(settings, new[] { 101, 102 });
        Check(picks.Change(1, 101, false, _ => 0));
        Check(picks.MarkReady(3, 2) && picks.ReadyMask == 4);
        Check(!picks.Change(1, -1, true, _ => 0) && picks.ReadyMask == 4);
        picks.Fill(_ => 0);
        Check(picks.AllPicked && picks.ReadyMask == 4 && !picks.CanStart(1000));
        for (int slot = 1; slot <= 4; slot++)
            Check(picks.MarkReady(slot, 30));
        Check(!picks.CanStart(34.999) && picks.CanStart(35));
        return Task.CompletedTask;
    }

    private static async Task MatchPacketAuthority()
    {
        var (hub, host) = await Host(3);
        var transport = new Fake(hub);
        var guest = new OnlineLobbyService(transport);
        await guest.JoinRoomAsync(hub.Id, "참가자");
        var pending = new Fake(hub);
        await pending.JoinAsync(hub.Id, default);
        int hostReceives = 0, guestReceives = 0;
        var packet = new OnlineMatchPacket { kind = OnlineMatchKind.Pick, a = 101 };
        host.MatchReceived += (sender, p) => { if (sender == guest.LocalPlayerId && p == packet) hostReceives++; };
        guest.MatchReceived += (_, p) => { if (p == packet) guestReceives++; };
        guest.SendMatch(packet);
        host.SendMatch(packet);
        pending.SendToHost(new LobbyMessage { kind = LobbyMessageKind.Match, match = packet });
        transport.Receive(guest.LocalPlayerId, false, new LobbyMessage { kind = LobbyMessageKind.Match, match = packet });
        Check(hostReceives == 1 && guestReceives == 1);
    }
    private static Task NoAutomaticConnection()
    {
        var t = new Fake(new Hub()); var s = new OnlineLobbyService(t);
        Check(t.Calls == 0 && s.State == OnlineState.Offline && s.Lobby == null); return Task.CompletedTask;
    }
    private static async Task RoomLists()
    {
        var t = new Fake(new Hub()); var s = new OnlineLobbyService(t); await s.BrowseRoomsAsync();
        t.Rooms(new[] { new OnlineRoomInfo("b", "Zulu", 4, 4, true), new OnlineRoomInfo("a", "Alpha", 1, 2, true) });
        Check(s.Rooms.Count == 2 && s.Rooms[0].RoomName == "Alpha" && !s.Rooms[1].CanJoin);
        t.Rooms(Array.Empty<OnlineRoomInfo>()); Check(s.Rooms.Count == 0);
        await s.LeaveAsync(); Check(s.State == OnlineState.Offline);
    }
    private static async Task Registration()
    {
        var (h, host) = await Host(); var g = await Join(h, "손님");
        Check(host.IsHost && !g.IsHost && host.State == OnlineState.InLobby && g.State == OnlineState.InLobby);
        Check(g.Lobby.players.Single(p => !p.isHost).nickname == "손님");
        Check(host.Lobby.revision == g.Lobby.revision && g.Lobby.players.All(p => p.isRegistered));
        Check(h.Id.Length == 32 && host.Lobby.capacity == 4);
    }
    private static async Task Ready()
    {
        var (h, host) = await Host(); var a = await Join(h); var b = await Join(h); var c = await Join(h);
        a.SetReady(true); b.SetReady(true); Check(!host.Lobby.CanStart);
        c.SetReady(true); Check(host.Lobby.CanStart && a.Lobby.CanStart);
        Check(host.Lobby.ToGameStartSettings().playerCount == 4);
        c.SetReady(false); Check(!host.Lobby.CanStart);
    }
    private static async Task Authority()
    {
        var (h, host) = await Host(); var g = await Join(h);
        Throws(() => g.UpdateRoomSettings(LobbyRules.DefaultSettings()), OnlineErrorCode.Rejected);
        int revision = host.Lobby.revision;
        h.Guests[0].SendToHost(new LobbyMessage { kind = LobbyMessageKind.Snapshot, snapshot = g.Lobby });
        Check(host.Lobby.revision == revision);
        var forged = g.Lobby; forged.revision += 100;
        h.Guests[0].Receive(900, false, new LobbyMessage { kind = LobbyMessageKind.Snapshot, snapshot = forged });
        Check(g.Lobby.revision == revision);
    }
    private static async Task SenderIdentity()
    {
        var (h, host) = await Host(); var a = await Join(h); var b = await Join(h); a.SetReady(true);
        Check(host.Lobby.players.Single(p => p.connectionId == a.LocalPlayerId).isReady);
        Check(!host.Lobby.players.Single(p => p.connectionId == b.LocalPlayerId).isReady);
    }
    private static async Task SettingsReset()
    {
        var (h, host) = await Host(2); var g = await Join(h); g.SetReady(true); Check(host.Lobby.CanStart);
        var next = host.Lobby.settings; next.mapType = (int)MapType.Grassland; host.UpdateRoomSettings(next);
        Check(!host.Lobby.CanStart && g.Lobby.settings.mapType == (int)MapType.Grassland);
        next.playerCount = 3; Throws(() => host.UpdateRoomSettings(next));
    }

    private static async Task InputDeviceSync()
    {
        var (h, host) = await Host(2);
        var guest = await Join(h);
        guest.SetReady(true);
        guest.SetInputDevice(OnlineInputDevice.Gamepad);
        Check(host.Lobby.players[0].inputDevice == OnlineInputDevice.Keyboard);
        Check(host.Lobby.players[1].inputDevice == OnlineInputDevice.Gamepad);
        Check(guest.Lobby.players[1].inputDevice == OnlineInputDevice.Gamepad);
        host.SetInputDevice(OnlineInputDevice.Gamepad);
        guest.SetInputDevice(OnlineInputDevice.Keyboard);
        Check(guest.Lobby.players[0].inputDevice == OnlineInputDevice.Gamepad);
        Check(host.Lobby.players[1].inputDevice == OnlineInputDevice.Keyboard);
        Check(host.Lobby.CanStart && guest.Lobby.CanStart);
        await guest.LeaveAsync();
        var replacement = await Join(h);
        Check(replacement.Lobby.players[1].slot == 2 && replacement.Lobby.players[1].inputDevice == OnlineInputDevice.Keyboard);
    }

    private static async Task InputDeviceAuthority()
    {
        var (h, host) = await Host(3);
        var guest = await Join(h);
        var pending = new Fake(h);
        await pending.JoinAsync(h.Id, default);
        int revision = host.Lobby.revision;
        pending.SendToHost(new LobbyMessage { kind = LobbyMessageKind.InputDevice, inputDevice = OnlineInputDevice.Gamepad });
        h.Guests[0].SendToHost(new LobbyMessage { kind = LobbyMessageKind.InputDevice, inputDevice = (OnlineInputDevice)99 });
        Check(host.Lobby.revision == revision && host.Lobby.players.All(p => p.inputDevice == OnlineInputDevice.Keyboard));
        var invalid = guest.Lobby;
        invalid.revision++;
        invalid.players[0].inputDevice = (OnlineInputDevice)99;
        h.Guests[0].Receive(host.LocalPlayerId, true, new LobbyMessage { kind = LobbyMessageKind.Snapshot, snapshot = invalid });
        Check(guest.Lobby.players[0].inputDevice == OnlineInputDevice.Keyboard);
    }
    private static async Task TeamModes()
    {
        foreach (var mode in new[] { TeamMode.TeamMode1, TeamMode.TeamMode2 })
        {
            var (h, host) = await Host(4, true); var a = await Join(h); var b = await Join(h); var c = await Join(h);
            var next = host.Lobby.settings; next.teamMode = mode; next.playerTeams = new[] { 1, 2, 1, 2 };
            host.UpdateRoomSettings(next); a.SetReady(true); b.SetReady(true); c.SetReady(true);
            var game = host.Lobby.ToGameStartSettings();
            Check(MatchCompositionRule.GetPersonTeamSlot(game, PlayerSlot.Player2) == TeamSlot.TeamB);
            Check(MatchCompositionRule.GetControlledCharacter(game, PlayerSlot.Player3) ==
                (mode == TeamMode.TeamMode1 ? PlayerSlot.Player1 : PlayerSlot.Player3));
            Check(MatchCompositionRule.GetCharacterCount(game) == (mode == TeamMode.TeamMode1 ? 2 : 4));
        }
    }
    private static async Task TeamCapacity()
    {
        var (h, host) = await Host(4, true); await Join(h); var b = await Join(h); await Join(h);
        int errors = 0; b.Error += _ => errors++; b.SetTeam(1);
        Check(errors == 1 && host.Lobby.players.Single(p => p.connectionId == b.LocalPlayerId).team == 2);
    }
    private static async Task TeamVacancy()
    {
        var (h, host) = await Host(4, true); var a = await Join(h); a.SetTeam(2);
        var b = await Join(h); var c = await Join(h);
        Check(host.Lobby.players.Count(p => p.team == 1) == 2 && host.Lobby.players.Count(p => p.team == 2) == 2);
        a.SetReady(true); b.SetReady(true); c.SetReady(true); Check(host.Lobby.CanStart);
    }
    private static async Task LeaveAndRejoin()
    {
        var (h, host) = await Host(); var a = await Join(h); var b = await Join(h); var c = await Join(h);
        int oldId = a.LocalPlayerId; a.SetReady(true); b.SetReady(true); c.SetReady(true); await a.LeaveAsync();
        Check(b.Lobby.players.Single(p => p.connectionId == b.LocalPlayerId).slot == 3 && !b.Lobby.CanStart);
        Check(!b.Lobby.players.Single(p => p.connectionId == b.LocalPlayerId).isReady);
        var replacement = await Join(h);
        Check(replacement.LocalPlayerId != oldId && replacement.Lobby.players.Single(p => p.connectionId == replacement.LocalPlayerId).slot == 2);
    }
    private static async Task KickAuthority()
    {
        var (h, host) = await Host();
        var removed = await Join(h, "추방 대상");
        var remaining = await Join(h, "남은 참가자");
        int removedId = removed.LocalPlayerId;
        int remainingId = remaining.LocalPlayerId;
        removed.SetReady(true);
        remaining.SetReady(true);
        Throws(() => remaining.KickPlayer(removedId), OnlineErrorCode.Rejected);
        Throws(() => host.KickPlayer(host.LocalPlayerId));
        Throws(() => host.KickPlayer(999));
        Check(host.Lobby.players.Length == 3 && removed.State == OnlineState.InLobby);
        host.KickPlayer(removedId);
        Check(removed.State == OnlineState.Offline && removed.Lobby == null);
        Check(host.Lobby.players.Length == 2 && remaining.Lobby.revision == host.Lobby.revision &&
            remaining.Lobby.players.All(p => p.connectionId != removedId) &&
            remaining.Lobby.players.Single(p => p.connectionId == remainingId).slot == 3 &&
            !remaining.Lobby.players.Single(p => p.connectionId == remainingId).isReady);
        Throws(() => host.KickPlayer(removedId));
        var replacement = await Join(h, "신규 참가자");
        Check(host.IsHost && replacement.Lobby.players.Single(p => p.connectionId == replacement.LocalPlayerId).slot == 2);
    }

    private static async Task DefensiveCopies()
    {
        var (h, host) = await Host(4, true); var g = await Join(h);
        var external = host.Lobby; external.players[0].nickname = "overwrite"; external.settings.playerTeams[0] = 2;
        Check(host.Lobby.players[0].nickname == "방장" && g.Lobby.players[0].nickname == "방장" && host.Lobby.settings.playerTeams[0] == 1);
        var input = host.Lobby.settings; host.UpdateRoomSettings(input); input.playerTeams[0] = 2;
        Check(host.Lobby.settings.playerTeams[0] == 1);
    }
    private static async Task RevisionOrdering()
    {
        var (h, host) = await Host(); var g = await Join(h); var old = g.Lobby; g.SetReady(true); int revision = g.Lobby.revision;
        h.Guests[0].Receive(1, true, new LobbyMessage { kind = LobbyMessageKind.Snapshot, snapshot = old }); Check(g.Lobby.revision == revision);
    }
    private static async Task InvalidSnapshot()
    {
        var (h, host) = await Host(); var g = await Join(h); int errors = 0; g.Error += _ => errors++;
        var bad = g.Lobby; bad.revision++; bad.players[1].slot = bad.players[0].slot;
        h.Guests[0].Receive(1, true, new LobbyMessage { kind = LobbyMessageKind.Snapshot, snapshot = bad });
        Check(errors == 1 && g.Lobby.revision == host.Lobby.revision);
        bad = g.Lobby; bad.sessionId = Guid.NewGuid().ToString("N"); bad.revision++;
        h.Guests[0].Receive(1, true, new LobbyMessage { kind = LobbyMessageKind.Snapshot, snapshot = bad });
        Check(errors == 2 && g.Lobby.sessionId == h.Id);
    }
    private static async Task InvalidMessages()
    {
        var (h, host) = await Host(); var g = await Join(h); int errors = 0; g.Error += _ => errors++;
        h.Guests[0].SendToHost(new LobbyMessage { protocol = 99, kind = LobbyMessageKind.Ready, ready = true });
        h.Guests[0].SendToHost(new LobbyMessage { kind = LobbyMessageKind.Hello, nickname = "" });
        Check(errors == 2 && !host.Lobby.players.Single(p => !p.isHost).isReady);
    }
    private static async Task HostLoss()
    {
        var (h, host) = await Host(); var g = await Join(h); int errors = 0; g.Error += _ => errors++; await host.LeaveAsync();
        Check(g.State == OnlineState.Offline && g.Lobby == null && !g.IsHost && errors == 1);
    }
    private static async Task FailureRetry()
    {
        var t = new Fake(new Hub()) { FailNext = true }; var s = new OnlineLobbyService(t);
        await ThrowsAsync(() => s.CreateRoomAsync(Request()), OnlineErrorCode.ConnectionFailed);
        Check(s.State == OnlineState.Offline && s.Lobby == null); await s.CreateRoomAsync(Request()); Check(s.State == OnlineState.InLobby);
        await s.LeaveAsync(); await s.BrowseRoomsAsync(); Check(s.State == OnlineState.BrowsingRooms);
    }
    private static async Task FullRoom()
    {
        var (h, host) = await Host(2); await Join(h); var s = new OnlineLobbyService(new Fake(h));
        await ThrowsAsync(() => s.JoinRoomAsync(h.Id, "추가"), OnlineErrorCode.ConnectionFailed);
        Check(s.State == OnlineState.Offline && host.Lobby.players.Length == 2 && h.HostStarts == 1);
    }
    private static async Task Cancellation()
    {
        var (h, host) = await Host(); var t = new Fake(h) { HoldSnapshots = true }; var s = new OnlineLobbyService(t);
        using var cancel = new CancellationTokenSource(); var pending = s.JoinRoomAsync(h.Id, "취소", cancel.Token);
        Check(!pending.IsCompleted); cancel.Cancel(); await Cancelled(pending);
        Check(s.State == OnlineState.Offline && s.Lobby == null && host.Lobby.players.Length == 1);
    }
    private static async Task ConcurrentOperations()
    {
        var (h, host) = await Host(); var s = new OnlineLobbyService(new Fake(h) { HoldSnapshots = true });
        using var cancel = new CancellationTokenSource(); var pending = s.JoinRoomAsync(h.Id, "대기", cancel.Token);
        await ThrowsAsync(() => s.BrowseRoomsAsync(), OnlineErrorCode.Busy); cancel.Cancel(); await Cancelled(pending);
    }
    private static async Task WaitForRegistration()
    {
        var (h, host) = await Host(); var t = new Fake(h) { HoldSnapshots = true }; var s = new OnlineLobbyService(t);
        var pending = s.JoinRoomAsync(h.Id, "확인"); Check(!pending.IsCompleted && s.State == OnlineState.JoiningRoom);
        t.HoldSnapshots = false; t.Receive(1, true, new LobbyMessage { kind = LobbyMessageKind.Snapshot, snapshot = host.Lobby });
        await pending; Check(s.State == OnlineState.InLobby);
    }
    private static async Task Disposal()
    {
        var t = new Fake(new Hub()); var s = new OnlineLobbyService(t); await s.DisposeAsync(); int events = 0; s.RoomsChanged += _ => events++;
        t.Rooms(new[] { new OnlineRoomInfo("id", "name", 1, 4, true) }); Check(events == 0);
        try { await s.BrowseRoomsAsync(); throw new Exception("Expected disposed"); } catch (ObjectDisposedException) { }
    }
    private static async Task SubscriberExceptions()
    {
        var s = new OnlineLobbyService(new Fake(new Hub())); s.StateChanged += _ => throw new Exception("subscriber");
        s.LobbyChanged += _ => throw new Exception("subscriber"); await s.CreateRoomAsync(Request()); Check(s.State == OnlineState.InLobby && s.Lobby != null);
    }
    private static async Task EarlyRequests()
    {
        var h = new Hub(); var t = new Fake(h); var host = new OnlineLobbyService(t);
        t.BeforeHostReturn = () =>
        {
            var early = new Fake(h); early.JoinAsync(h.Id, default).GetAwaiter().GetResult();
            early.SendToHost(new LobbyMessage { kind = LobbyMessageKind.Hello, nickname = "빠른 참가" });
        };
        await host.CreateRoomAsync(Request()); Check(host.Lobby.players.Length == 2 && host.Lobby.players[1].isRegistered && host.Lobby.players[1].nickname == "빠른 참가");
    }
    private static async Task PrematureReady()
    {
        var (h, host) = await Host(); var early = new Fake(h); await early.JoinAsync(h.Id, default);
        early.SendToHost(new LobbyMessage { kind = LobbyMessageKind.Ready, ready = true });
        Check(!host.Lobby.players.Single(p => !p.isHost).isReady && !host.Lobby.players.Single(p => !p.isHost).isRegistered);
    }

    private static async Task PasswordAdmission()
    {
        var h = new Hub();
        var host = new OnlineLobbyService(new Fake(h));
        var request = Request(2);
        request.IsVisible = false;
        request.Password = "test-password";
        await host.CreateRoomAsync(request);
        var guest = new OnlineLobbyService(new Fake(h));
        await ThrowsAsync(() => guest.JoinRoomAsync(h.Id, "손님"), OnlineErrorCode.PasswordRequired);
        Check(guest.Lobby == null && host.Lobby.players.Length == 1);
        await ThrowsAsync(() => guest.JoinRoomAsync(h.Id, "손님", "incorrect", default), OnlineErrorCode.InvalidPassword);
        Check(guest.Lobby == null && host.Lobby.players.Length == 1);
        await guest.JoinRoomAsync(h.Id, "손님", request.Password, default);
        guest.SetNickname("이름을 바꾼 손님");
        guest.SetReady(true);
        Check(host.Lobby.CanStart && guest.Lobby.players.Any(p => p.nickname == "이름을 바꾼 손님"));
    }

    private static async Task PrivateSnapshot()
    {
        var (h, host) = await Host(2);
        var guest = new Fake(h);
        int snapshots = 0;
        guest.MessageReceived += (_, _, message) => { if (message.kind == LobbyMessageKind.Snapshot) snapshots++; };
        await guest.JoinAsync(h.Id, default);
        guest.SendToHost(new LobbyMessage { kind = LobbyMessageKind.Sync });
        Check(snapshots == 0);
        guest.SendToHost(new LobbyMessage { kind = LobbyMessageKind.Hello, nickname = "손님" });
        Check(snapshots == 1 && host.Lobby.players.Any(p => p.nickname == "손님"));
    }
    private static CreateOnlineRoom Request(int count = 4, bool team = false) => new CreateOnlineRoom
    { RoomName = "테스트 방", Nickname = "방장", Settings = LobbyRules.DefaultSettings(count, team) };
    private static async Task<(Hub, OnlineLobbyService)> Host(int count = 4, bool team = false)
    { var h = new Hub(); var s = new OnlineLobbyService(new Fake(h)); await s.CreateRoomAsync(Request(count, team)); return (h, s); }
    private static async Task<OnlineLobbyService> Join(Hub h, string name = "손님")
    { var s = new OnlineLobbyService(new Fake(h)); await s.JoinRoomAsync(h.Id, name); return s; }
    private static void Check(bool condition) { if (!condition) throw new Exception("Assertion failed"); }
    private static void Throws(Action call, OnlineErrorCode? code = null)
    { try { call(); } catch (OnlineServiceException e) { Check(code == null || e.Code == code); return; } throw new Exception("Expected OnlineServiceException"); }
    private static async Task ThrowsAsync(Func<Task> call, OnlineErrorCode? code = null)
    { try { await call(); } catch (OnlineServiceException e) { Check(code == null || e.Code == code); return; } throw new Exception("Expected OnlineServiceException"); }
    private static async Task Cancelled(Task task)
    { try { await task; } catch (OperationCanceledException) { return; } throw new Exception("Expected cancellation"); }

    private sealed class Hub
    { public Fake Host; public List<Fake> Guests = new List<Fake>(); public string Id; public int Capacity, NextId = 1, HostStarts; }
    private sealed class Fake : IOnlineTransport
    {
        private readonly Hub hub;
        public bool IsHost { get; private set; }
        public bool IsConnected { get; private set; }
        public int LocalPlayerId { get; private set; }
        public bool FailNext, HoldSnapshots;
        public Action BeforeHostReturn;
        public int Calls;
        public IReadOnlyList<int> ConnectedPlayers => hub.Host == null ? Array.Empty<int>() :
            new[] { hub.Host.LocalPlayerId }.Concat(hub.Guests.Select(g => g.LocalPlayerId)).ToArray();
        public event Action<IReadOnlyList<OnlineRoomInfo>> RoomsReceived;
        public event Action<int> PlayerJoined;
        public event Action<int> PlayerLeft;
        public event Action<int, bool, LobbyMessage> MessageReceived;
        public event Action<string> Disconnected;
        public Fake(Hub h) { hub = h; }
        private void Begin(CancellationToken token)
        { Calls++; token.ThrowIfCancellationRequested(); if (FailNext) { FailNext = false; throw new OnlineServiceException(OnlineErrorCode.ConnectionFailed, "Simulated failure"); } }
        public Task BrowseAsync(CancellationToken token) { Begin(token); IsConnected = true; Rooms(Array.Empty<OnlineRoomInfo>()); return Task.CompletedTask; }
        public Task HostAsync(string id, string name, int capacity, bool visible, CancellationToken token)
        {
            Begin(token); hub.Host = this; hub.Id = id; hub.Capacity = capacity; hub.HostStarts++;
            LocalPlayerId = hub.NextId++; IsHost = true; IsConnected = true;
            PlayerJoined?.Invoke(LocalPlayerId); BeforeHostReturn?.Invoke(); return Task.CompletedTask;
        }
        public Task JoinAsync(string id, CancellationToken token)
        {
            Begin(token); if (hub.Host == null || id != hub.Id || hub.Guests.Count + 1 >= hub.Capacity)
                throw new OnlineServiceException(OnlineErrorCode.ConnectionFailed, "Room unavailable");
            LocalPlayerId = hub.NextId++; IsConnected = true; hub.Guests.Add(this);
            hub.Host.PlayerJoined?.Invoke(LocalPlayerId); return Task.CompletedTask;
        }
        public Task LeaveAsync()
        {
            Calls++;
            if (IsConnected)
            {
                IsConnected = false;
                if (IsHost)
                {
                    hub.Host = null;
                    foreach (var g in hub.Guests.ToArray()) { g.IsConnected = false; g.Disconnected?.Invoke("Host disconnected"); }
                    hub.Guests.Clear();
                }
                else if (hub.Guests.Remove(this)) hub.Host?.PlayerLeft?.Invoke(LocalPlayerId);
            }
            IsHost = false; return Task.CompletedTask;
        }
        public void DisconnectPlayer(int playerId)
        {
            if (!IsHost) throw new OnlineServiceException(OnlineErrorCode.Rejected, "Host only");
            var guest = hub.Guests.Single(g => g.LocalPlayerId == playerId);
            hub.Guests.Remove(guest);
            guest.IsConnected = false;
            PlayerLeft?.Invoke(playerId);
            guest.Disconnected?.Invoke("Kicked by host");
        }
        public void SendToHost(LobbyMessage message) => hub.Host.Receive(LocalPlayerId, false, message);
        public void SendToPlayer(int id, LobbyMessage message) => hub.Guests.SingleOrDefault(g => g.LocalPlayerId == id)?.Receive(LocalPlayerId, true, message);
        public void Rooms(IReadOnlyList<OnlineRoomInfo> list) => RoomsReceived?.Invoke(list);
        public void Receive(int sender, bool host, LobbyMessage message)
        {
            if (HoldSnapshots && message.kind == LobbyMessageKind.Snapshot) return;
            MessageReceived?.Invoke(sender, host, new LobbyMessage
            { protocol = message.protocol, kind = message.kind, nickname = message.nickname, password = message.password, ready = message.ready,
                team = message.team, inputDevice = message.inputDevice, error = message.error, errorCode = message.errorCode,
                snapshot = message.snapshot?.Copy(), match = message.match });
        }
    }
}
