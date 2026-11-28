using System;
using System.Collections.Generic;
using System.Linq;
using YutArena.Common;

namespace YutArena.Online
{
    // Pure host rules, independent of Unity UI, clocks, and transport callbacks.
    internal sealed class OnlinePickAuthority
    {
        internal const int Empty = -1;
        private readonly int[] leaders;
        private readonly TeamSlot[] teams;
        private readonly int[] available;
        private readonly int[] picks;
        private readonly bool uniquePerTeam;

        internal OnlinePickAuthority(GameStartSettings settings, IEnumerable<int> catalog)
        {
            available = catalog.Where(id => id >= 0).Distinct().ToArray();
            if (available.Length == 0) throw new ArgumentException("캐릭터 목록이 비어 있습니다.");
            picks = Enumerable.Repeat(Empty, settings.playerCount).ToArray();
            leaders = new int[picks.Length];
            teams = new TeamSlot[picks.Length];
            bool shared = MatchCompositionRule.UsesSharedTeamCharacter(settings);
            uniquePerTeam = settings.isTeamMode && settings.teamMode == TeamMode.TeamMode2;
            if (uniquePerTeam && available.Length < 2) throw new ArgumentException("2대2는 캐릭터가 두 명 이상 필요합니다.");
            for (int i = 0; i < picks.Length; i++)
            {
                teams[i] = MatchCompositionRule.GetPersonTeamSlot(settings, (PlayerSlot)(i + 1));
                leaders[i] = shared ? Array.IndexOf(teams, teams[i], 0, i + 1) : i;
            }
        }

        internal bool AllPicked => picks.All(id => id != Empty);
        internal int[] Snapshot() => (int[])picks.Clone();
        internal bool Change(int slot, int id, bool unlock, Func<int, int> draw)
        {
            int index = slot - 1;
            if (index < 0 || index >= picks.Length || leaders[index] != index) return false;
            if (unlock ? picks[index] == Empty : picks[index] != Empty) return false;
            if (!unlock)
            {
                var choices = available.Where(c => !uniquePerTeam ||
                    !picks.Where((pick, i) => i != index && teams[i] == teams[index]).Contains(c)).ToArray();
                if (id == Empty && choices.Length != 0) id = choices[draw(choices.Length)];
                if (!choices.Contains(id)) return false;
            }
            else id = Empty;
            for (int i = 0; i < picks.Length; i++)
                if (leaders[i] == index) picks[i] = id;
            return true;
        }

        internal void Fill(Func<int, int> draw)
        {
            for (int i = 0; i < picks.Length; i++)
                if (picks[i] == Empty) Change(i + 1, Empty, false, draw);
        }
    }
}
