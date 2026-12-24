using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace YutArena.UI
{
    [Serializable]
    public sealed class ResultPlayerView
    {
        [SerializeField] private Image marker;
        [SerializeField] private TMP_Text number;
        [SerializeField] private TMP_Text characterName;

        public void Bind(Image source, TMP_Text sourceNumber, string playerNumber, string name)
        {
            marker.gameObject.SetActive(true);
            marker.sprite = source != null ? source.sprite : null;
            marker.enabled = source != null && source.enabled;
            if (source != null) marker.color = source.color;
            number.text = playerNumber;
            if (sourceNumber != null) number.color = sourceNumber.color;
            characterName.text = name;
        }

        public void Hide()
        {
            marker.gameObject.SetActive(false);
            characterName.text = string.Empty;
        }

        public void SetTeamStyle(bool shared, bool showName)
        {
            number.fontSize = shared ? 26 : 24;
            characterName.fontSizeMax = shared ? 31 : 28;
            characterName.gameObject.SetActive(showName);
        }
    }

    [Serializable]
    public sealed class ResultTeamView
    {
        [SerializeField] private GridLayoutGroup markerGrid;
        [SerializeField] private GridLayoutGroup nameGrid;
        [SerializeField] private ResultPlayerView[] players;

        public int Capacity => players.Length;
        public ResultPlayerView this[int index] => players[index];

        // 승리 카드와 순위 행 모두 2인 1조는 한 줄, 2 대 2는 한 명씩 두 줄로 표시한다.
        public void Arrange(bool shared, int count)
        {
            int size = shared ? 66 : 60;
            markerGrid.constraintCount = shared ? 2 : 1;
            markerGrid.cellSize = new Vector2(size, size);
            float rowStep = nameGrid.cellSize.y + nameGrid.spacing.y;
            markerGrid.spacing = new Vector2(markerGrid.spacing.x, rowStep - size);

            var markers = (RectTransform)markerGrid.transform;
            var names = (RectTransform)nameGrid.transform;
            float markerWidth = shared ? size * 2 + markerGrid.spacing.x : size;
            float left = markers.anchoredPosition.x + markerWidth;
            names.anchoredPosition = new Vector2(left + (shared ? 25f : 16f), names.anchoredPosition.y);
            for (int i = 0; i < players.Length; i++)
            {
                if (i >= count) players[i].Hide();
                players[i].SetTeamStyle(shared, i < count && (!shared || i == 0));
            }
        }
    }
}
