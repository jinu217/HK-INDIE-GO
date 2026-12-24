using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace YutArena.UI
{
    public sealed class TitleHelpPanel : MonoBehaviour
    {
        private enum Tab { Rules, Characters, Maps, Modes }

        [Serializable]
        public class Page
        {
            public Button button;
            public TMP_Text label;
            public GameObject body;
            public ScrollRect scroll;
        }

        [Serializable]
        public class PageGroup
        {
            public Sprite normal, selected;
            public Page[] pages;
            public GameObject cover;

            public void Bind(Action<int> onSelect = null)
            {
                for (int i = 0; i < pages.Length; i++)
                {
                    int index = i;
                    pages[i].button.onClick.AddListener(() =>
                    {
                        Select(index);
                        onSelect?.Invoke(index);
                    });
                }
            }

            public void Select(int index)
            {
                if (cover) cover.SetActive(index < 0);
                for (int i = 0; i < pages.Length; i++)
                {
                    Page page = pages[i];
                    bool active = i == index;
                    page.button.image.sprite = active ? selected : normal;
                    if (page.label) page.label.color = active ? Color.white : Ink;
                    if (page.body) page.body.SetActive(active);
                    if (active && page.scroll)
                    {
                        page.scroll.StopMovement();
                        page.scroll.verticalNormalizedPosition = 1;
                    }
                }
            }
        }

        [Serializable]
        public class Character
        {
            public CharacterData data;
            public string name, passive, active, cost;
            [TextArea] public string passiveText, activeText, story;
        }

        private static readonly Color Ink = new Color32(31, 51, 78, 255);
        [SerializeField] private Tab initialTab;
        public RectTransform layout;
        public Button closeButton;
        public PageGroup tabs, rules, roster, characterTabs, maps, modes;
        public Button[] modeCards, diagrams;
        public Button zoomOverlay;
        public Image enlargedDiagram;

        [Header("Character details")]
        public Character[] characters;
        public Image portrait, passiveIcon, activeIcon;
        public TMP_Text characterName, passiveName, activeName, passiveText, activeText, cost, story;

        private void Awake()
        {
            closeButton.onClick.AddListener(() => gameObject.SetActive(false));
            tabs.Bind(_ => modes.Select(-1));
            rules.Bind();
            maps.Bind();
            modes.Bind();
            roster.Bind(ShowCharacter);
            characterTabs.Bind();
            for (int i = 0; i < modeCards.Length; i++)
            {
                int index = i;
                modeCards[i].onClick.AddListener(() => modes.Select(index));
            }
            foreach (Button diagram in diagrams)
            {
                diagram.onClick.AddListener(() =>
                {
                    enlargedDiagram.sprite = diagram.image.sprite;
                    zoomOverlay.gameObject.SetActive(true);
                });
            }
            zoomOverlay.onClick.AddListener(HideZoom);
        }

        private void OnEnable()
        {
            FitLayout();
            HideZoom();
            tabs.Select((int)initialTab);
            rules.Select(0);
            maps.Select(0);
            modes.Select(-1);
            roster.Select(0);
            ShowCharacter(0);
            characterTabs.Select(0);
        }

        private void OnRectTransformDimensionsChange()
        {
            if (layout && isActiveAndEnabled) FitLayout();
        }

        private void FitLayout()
        {
            Rect bounds = ((RectTransform)transform).rect;
            layout.localScale = Vector3.one * Mathf.Min(bounds.width / layout.rect.width,
                bounds.height / layout.rect.height);
        }

        private void ShowCharacter(int index)
        {
            Character c = characters[index];
            portrait.sprite = c.data.illustrationImage;
            passiveIcon.sprite = c.data.passive_Icon;
            activeIcon.sprite = c.data.active_Icon;
            characterName.text = c.name;
            passiveName.text = c.passive;
            activeName.text = c.active;
            passiveText.text = c.passiveText;
            activeText.text = c.activeText;
            cost.text = "SP " + c.cost;
            story.text = string.IsNullOrWhiteSpace(c.story) ? c.name + "의 이야기\n\n준비 중입니다." : c.story;
        }

        private void HideZoom() => zoomOverlay.gameObject.SetActive(false);

        public bool TryGoBack()
        {
            if (zoomOverlay.gameObject.activeSelf)
            {
                HideZoom();
                return true;
            }

            foreach (var page in modes.pages)
            {
                if (!page.body.activeInHierarchy) continue;
                modes.Select(-1);
                return true;
            }
            return false;
        }
    }
}
