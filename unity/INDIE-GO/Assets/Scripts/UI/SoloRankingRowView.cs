using TMPro;
using UnityEngine;

namespace YutArena.UI
{
    public sealed class SoloRankingRowView : MonoBehaviour
    {
        [SerializeField] private TMP_Text rank;
        [SerializeField] private TMP_Text score;
        [SerializeField] private ResultPlayerView player;

        public ResultPlayerView Player => player;

        public void SetResult(int place, string value, Color firstPlaceColor)
        {
            rank.text = $"{place}위";
            if (place == 1) rank.color = firstPlaceColor;
            score.text = value;
        }
    }
}
