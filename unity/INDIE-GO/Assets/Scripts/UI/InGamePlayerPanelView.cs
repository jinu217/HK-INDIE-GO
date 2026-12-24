using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using YutArena.Common;

namespace YutArena.UI
{
    /// <summary>
    /// 플레이어 한 명의 인게임 HUD 정보를 표시합니다.
    /// </summary>
    public sealed class InGamePlayerPanelView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        [Tooltip("플레이어 번호 이미지")]
        [SerializeField] private Image playerNumberImage;
        [SerializeField] private GameObject skillRoot;
        private Sprite originalNumberSprite;
        private bool capturedNumberSprite;

        public void RefreshTeamNumberImage(GameStartSettings settings, int personNumber)
        {
            if (playerNumberImage == null) return;
            if (!capturedNumberSprite)
            {
                originalNumberSprite = playerNumberImage.sprite;
                capturedNumberSprite = true;
            }
            var team = settings != null && settings.isTeamMode
                ? MatchCompositionRule.GetPersonTeamSlot(settings, (PlayerSlot)personNumber) : TeamSlot.None;
            var sprite = theme == null ? null : team == TeamSlot.TeamA ? theme.redTeamMarker
                : team == TeamSlot.TeamB ? theme.blueTeamMarker : null;
            playerNumberImage.sprite = sprite != null ? sprite : originalNumberSprite;
        }

        //============== 2인 1조: 팀 패널 번호 배지 ==============
        [Tooltip("2인 1조에서 팀원 번호 배지를 첫 배지 오른쪽에 둘 간격(배지 중심 사이 거리)")]
        [SerializeField] private float teammateBadgeSpacing = 46f;
        private RectTransform teammateBadge;
        private Image teammateBadgeImage;

        // 번호 배지 묶음(이미지+숫자). 이미지의 부모가 패널 자신이면 이미지 자체를 묶음으로 본다.
        private RectTransform NumberBadgeRoot => playerNumberImage == null ? null
            : playerNumberImage.transform.parent != null && playerNumberImage.transform.parent != transform
                ? playerNumberImage.transform.parent as RectTransform
                : playerNumberImage.rectTransform;

        /// <summary>
        /// 2인 1조 팀 패널: 첫 배지에 팀 대표 번호, 바로 오른쪽 배지에 팀원 번호를 표시한다.
        /// secondPerson이 0이면 팀원 배지를 숨긴다.
        /// </summary>
        public void SetTeamBadges(GameStartSettings settings, int firstPerson, int secondPerson)
        {
            RefreshTeamNumberImage(settings, firstPerson);
            RectTransform root = NumberBadgeRoot;
            if (root == null) return;
            SetBadgeNumber(root, firstPerson);

            if (secondPerson <= 0)
            {
                HideTeammateBadge();
                return;
            }

            if (teammateBadge == null)
            {
                teammateBadge = Instantiate(root, root.parent, false);
                teammateBadge.name = root.name + "_Teammate";
                teammateBadge.anchoredPosition = root.anchoredPosition + new Vector2(teammateBadgeSpacing, 0f);
                teammateBadge.SetSiblingIndex(root.GetSiblingIndex() + 1);
                teammateBadgeImage = root == playerNumberImage.rectTransform
                    ? teammateBadge.GetComponent<Image>()
                    : teammateBadge.Find(playerNumberImage.name)?.GetComponent<Image>();
            }

            teammateBadge.gameObject.SetActive(true);
            if (teammateBadgeImage != null) teammateBadgeImage.sprite = playerNumberImage.sprite;
            SetBadgeNumber(teammateBadge, secondPerson);
        }

        //============== 2인 1조: 팀 패널 세로 위치 ==============
        private bool capturedPanelPosition;
        private Vector2 originalPanelPosition;

        /// <summary>
        /// 2인 1조 팀 패널은 세로 위치(y)를 0(화면 세로 가운데)으로 옮긴다.
        /// 다른 모드에서는 씬에 배치한 원래 위치로 되돌린다.
        /// </summary>
        public void SetSharedTeamPosition(bool sharedTeam)
        {
            var rt = transform as RectTransform;
            if (rt == null) return;
            if (!capturedPanelPosition)
            {
                originalPanelPosition = rt.anchoredPosition;
                capturedPanelPosition = true;
            }
            rt.anchoredPosition = sharedTeam
                ? new Vector2(originalPanelPosition.x, 0f)
                : originalPanelPosition;
        }

        /// <summary>개인전·2대2처럼 사람마다 패널을 쓰는 경우 팀원 배지를 숨긴다.</summary>
        public void HideTeammateBadge()
        {
            if (teammateBadge != null) teammateBadge.gameObject.SetActive(false);
        }

        private static void SetBadgeNumber(RectTransform badge, int personNumber)
        {
            TMP_Text number = badge.GetComponentInChildren<TMP_Text>(true);
            if (number != null) number.text = personNumber.ToString();
        }

        [Tooltip("선택한 캐릭터 이미지")]
        [SerializeField] private Image characterImage;
        [Tooltip("선택한 캐릭터 이름")]
        [SerializeField] private TMP_Text characterNameText;
        [Tooltip("패시브 스킬 이미지")]
        [SerializeField] private Image passiveSkillImage;
        [Tooltip("액티브 스킬 이미지")]
        [SerializeField] private Image activeSkillImage;
        [SerializeField] private InGameHUDTheme theme;

        [Header("Victory Conditions")]
        [SerializeField] private GameObject escapeVictoryPanel;
        [SerializeField] private TMP_Text currentEscapeCountText;
        [SerializeField] private TMP_Text targetEscapeCountText;
        [SerializeField] private GameObject classicVictoryPanel;
        [SerializeField] private Image[] classicPieceImages;
        [SerializeField] private KillTheKingPanelView killTheKingPanel;
        [Header("Available Pieces")]
        [Tooltip("게임 시작 시 플레이어의 말 개수만큼 복제할 이미지. 씬에서는 비활성화해 둡니다.")]
        [SerializeField] private Image availablePieceImageTemplate;
        [Tooltip("현재 차례일 때만 활성화할 테두리 또는 표식")]
        [SerializeField] private GameObject currentTurnHighlight;
        [Tooltip("이 플레이어의 패시브/액티브 상세 정보를 함께 표시할 공용 패널")]
        [SerializeField] private CharacterSkillDetailPanelView skillDetailPanel;
        [Min(0f)]
        [Tooltip("마우스를 올린 뒤 스킬 상세 패널이 표시될 때까지의 시간(초)")]
        [SerializeField] private float hoverDelaySeconds = 1f;

        private CharacterData currentCharacter;
        private Coroutine hoverCoroutine;
        private bool skillsVisible = true;
        private readonly List<Image> availablePieceImages = new List<Image>();
        private PlayerRuntimeData availablePieceRuntimeData;

        public void Refresh(PlayerController player, GameStartSettings settings, int escapeScore)
        {
            if (player == null || player.RuntimeData == null)
            {
                gameObject.SetActive(false);
                return;
            }

            gameObject.SetActive(true);

            CharacterData character = player.SelectedCharacter;
            currentCharacter = character;
            skillsVisible = settings == null || settings.gameMode != GameMode.Classic;
            if (skillRoot != null) skillRoot.SetActive(skillsVisible);
            if (!skillsVisible)
            {
                CancelHover();
                if (skillDetailPanel != null) skillDetailPanel.Hide();
            }
            SetText(
                characterNameText,
                character != null && !string.IsNullOrWhiteSpace(character.char_Name)
                    ? character.char_Name
                    : player.RuntimeData.PlayerName);

            if (characterImage != null)
            {
                characterImage.sprite = character != null ? character.char_Icon : null;
                characterImage.enabled = characterImage.sprite != null;
            }

            SetImage(passiveSkillImage, character != null ? character.passive_Icon : null);
            SetImage(activeSkillImage, character != null ? character.active_Icon : null);
            RefreshVictoryCondition(player, settings, escapeScore);
        }

        private static void SetImage(Image target, Sprite sprite)
        {
            if (target == null) return;
            target.sprite = sprite;
            target.enabled = sprite != null;
        }

        private bool detailPinned;

        public bool SetDetailPinned(bool visible)
        {
            CancelHover();
            detailPinned = visible && skillsVisible && currentCharacter != null && skillDetailPanel != null;
            if (detailPinned) skillDetailPanel.Show(currentCharacter);
            else if (skillDetailPanel != null) skillDetailPanel.Hide();
            return detailPinned;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (detailPinned || !skillsVisible || currentCharacter == null || skillDetailPanel == null) return;

            CancelHover();
            hoverCoroutine = StartCoroutine(ShowSkillDetailAfterDelay());
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (detailPinned) return;
            CancelHover();
            if (skillDetailPanel != null) skillDetailPanel.Hide();
        }

        private void OnDisable()
        {
            SetDetailPinned(false);
        }

        public void RefreshKingStatus(int hp, int maxHp, int escapedPieces)
        {
            if (killTheKingPanel != null) killTheKingPanel.Refresh(hp, maxHp, escapedPieces);
        }

        public void RefreshVictoryCondition(PlayerController player, GameStartSettings settings, int escapeScore)
        {
            if (player == null || player.RuntimeData == null) return;

            RefreshAvailablePieceImages(player);

            bool isEscape = settings != null && settings.gameMode == GameMode.Escape;
            bool isClassic = settings != null && settings.gameMode == GameMode.Classic;
            if (escapeVictoryPanel != null) escapeVictoryPanel.SetActive(isEscape);
            if (classicVictoryPanel != null) classicVictoryPanel.SetActive(isClassic);
            if (killTheKingPanel != null && settings?.gameMode != GameMode.KillTheKing)
                killTheKingPanel.gameObject.SetActive(false);

            if (isEscape)
            {
                SetText(currentEscapeCountText, Mathf.Max(0, escapeScore).ToString());
                SetText(targetEscapeCountText, settings.targetEscapeCount.ToString());
            }

            if (!isClassic || classicPieceImages == null) return;

            int finishedCount = 0;
            foreach (PlayerRuntimeData.PieceRuntimeData piece in player.RuntimeData.Pieces)
                if (piece.IsFinished) finishedCount++;

            for (int i = 0; i < classicPieceImages.Length; i++)
            {
                Image image = classicPieceImages[i];
                if (image == null) continue;
                Sprite[] sprites = theme == null ? null : i < finishedCount ? theme.finishedPieces : theme.unfinishedPieces;
                Sprite sprite = sprites != null && i < sprites.Length ? sprites[i] : null;
                image.sprite = sprite;
                image.enabled = sprite != null;
            }
        }

        private void RefreshAvailablePieceImages(PlayerController player)
        {
            if (availablePieceImageTemplate == null) return;

            int visibleCount;
            if (availablePieceRuntimeData != player.RuntimeData)
            {
                // 새 게임의 첫 표시에는 로비에서 정한 시작 말 수를 사용합니다.
                availablePieceRuntimeData = player.RuntimeData;
                visibleCount = player.RuntimeData.Pieces.Count;
            }
            else
            {
                // 이후에는 아직 판에 올라가지 않은 대기 말만 표시합니다.
                visibleCount = 0;
                foreach (PlayerRuntimeData.PieceRuntimeData piece in player.RuntimeData.Pieces)
                    if (piece.State == PieceState.Waiting) visibleCount++;
            }
            EnsurePieceImageCount(visibleCount);
            Sprite pieceSprite = player.SelectedCharacter != null
                ? player.SelectedCharacter.pieceImage : null;
            foreach (Image image in availablePieceImages)
            {
                if (image == null) continue;
                image.sprite = pieceSprite;
                image.enabled = pieceSprite != null;
                image.preserveAspect = true;
                image.raycastTarget = false;
                image.color = Color.white;
                image.gameObject.SetActive(true);
            }
            LayoutAvailablePieces();
        }

        // 한 줄에 다 들어가면 기존 HorizontalLayoutGroup 배치를 그대로 쓰고,
        // 넘치면(2인 1조 팀 말 8개 등) 줄 수를 늘려 각 줄 개수를 고르게 나눈다. (8개 → 4개씩 2줄)
        private void LayoutAvailablePieces()
        {
            var container = availablePieceImageTemplate.transform.parent as RectTransform;
            if (container == null) return;
            var row = container.GetComponent<HorizontalLayoutGroup>();
            RectTransform template = availablePieceImageTemplate.rectTransform;
            float spacing = row != null ? row.spacing : 3f;
            Vector2 cell = template.sizeDelta;
            int maxPerRow = Mathf.Max(1, Mathf.FloorToInt((container.rect.width + spacing) / (cell.x + spacing)));
            int count = availablePieceImages.Count;

            if (count <= maxPerRow)
            {
                if (row != null) row.enabled = true;
                return;
            }

            if (row != null) row.enabled = false;
            int rows = Mathf.CeilToInt(count / (float)maxPerRow);
            int perRow = Mathf.CeilToInt(count / (float)rows);
            for (int i = 0; i < count; i++)
            {
                Image image = availablePieceImages[i];
                if (image == null) continue;
                RectTransform rt = image.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 0.5f);
                rt.anchoredPosition = new Vector2(
                    (i % perRow) * (cell.x + spacing),
                    -cell.y * 0.5f - (i / perRow) * (cell.y + spacing));
            }
        }

        private void EnsurePieceImageCount(int pieceCount)
        {
            availablePieceImageTemplate.gameObject.SetActive(false);
            while (availablePieceImages.Count < pieceCount)
            {
                int index = availablePieceImages.Count;
                Image image = Instantiate(availablePieceImageTemplate,
                    availablePieceImageTemplate.transform.parent, false);
                image.name = $"Piece{index + 1}Image";
                availablePieceImages.Add(image);
            }

            while (availablePieceImages.Count > pieceCount)
            {
                int last = availablePieceImages.Count - 1;
                Image image = availablePieceImages[last];
                availablePieceImages.RemoveAt(last);
                if (image != null)
                {
                    image.gameObject.SetActive(false);
                    Destroy(image.gameObject);
                }
            }
        }

        public void SetTurnState(bool isCurrentTurn)
        {
            if (currentTurnHighlight != null)
                currentTurnHighlight.SetActive(isCurrentTurn);
        }

        private static void SetText(TMP_Text target, string value)
        {
            if (target != null) target.text = value;
        }

        private IEnumerator ShowSkillDetailAfterDelay()
        {
            yield return new WaitForSecondsRealtime(hoverDelaySeconds);
            hoverCoroutine = null;

            if (skillsVisible && skillDetailPanel != null && currentCharacter != null)
                skillDetailPanel.Show(currentCharacter);
        }

        private void CancelHover()
        {
            if (hoverCoroutine == null) return;

            StopCoroutine(hoverCoroutine);
            hoverCoroutine = null;
        }

    }
}
