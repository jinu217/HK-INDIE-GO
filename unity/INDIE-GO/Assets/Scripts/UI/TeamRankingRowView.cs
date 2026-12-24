using TMPro;
using UnityEngine;

namespace YutArena.UI
{
    public sealed class TeamRankingRowView : MonoBehaviour
    {
        [SerializeField] private TMP_Text rank;
        [SerializeField] private TMP_Text score;
        [SerializeField] private TMP_Text teamName;
        [SerializeField] private ResultTeamView team;

        public ResultTeamView Team => team;

        public void SetResult(int place, string value, Color firstPlaceColor, string label, Color teamColor)
        {
            rank.text = $"{place}위";
            if (place == 1) rank.color = firstPlaceColor;
            score.text = value;
            teamName.text = label;
            teamName.color = teamColor;
        }
    }
}
