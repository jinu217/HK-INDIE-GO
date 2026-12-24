using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace YutArena.UI
{
    public sealed class KillTheKingPanelView : MonoBehaviour
    {
        [SerializeField] private TMP_Text escapedCount;
        [SerializeField] private TMP_Text hpText;
        [SerializeField] private Image fill;
        [SerializeField] private RectTransform dividerTemplate;

        private readonly List<RectTransform> dividers = new List<RectTransform>();
        private int lastHp = -1, lastMaxHp, lastEscaped = -1;

        public void Refresh(int hp, int maxHp, int escapedPieces)
        {
            if (maxHp <= 0) return;
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            if (escapedPieces != lastEscaped)
            {
                escapedCount.text = escapedPieces.ToString();
                lastEscaped = escapedPieces;
            }

            hp = Mathf.Clamp(hp, 0, maxHp);
            if (hp == lastHp && maxHp == lastMaxHp) return;
            if (maxHp != lastMaxHp) LayoutDividers(maxHp);
            lastMaxHp = maxHp;
            lastHp = hp;

            fill.fillAmount = (float)hp / maxHp;
            hpText.text = $"{hp}<size=78%>/{maxHp}</size>";
        }

        private void LayoutDividers(int maxHp)
        {
            // 팀 HP에는 상한이 없다. 한 칸에 선과 채움이 들어갈 수 없으면 연속형으로 표시한다.
            float width = fill.rectTransform.rect.width;
            int count = width / maxHp >= dividerTemplate.rect.width * 2f ? maxHp - 1 : 0;
            while (dividers.Count < count)
            {
                var divider = Instantiate(dividerTemplate, dividerTemplate.parent, false);
                divider.name = $"Divider{dividers.Count + 1}";
                dividers.Add(divider);
            }
            for (int i = 0; i < dividers.Count; i++)
            {
                var divider = dividers[i];
                divider.gameObject.SetActive(i < count);
                if (i >= count) continue;
                float x = (i + 1f) / maxHp;
                divider.anchorMin = new Vector2(x, 0f);
                divider.anchorMax = new Vector2(x, 1f);
            }
        }
    }
}
