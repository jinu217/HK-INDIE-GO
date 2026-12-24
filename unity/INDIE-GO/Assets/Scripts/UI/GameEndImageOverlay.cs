using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using YutArena.InGame;
using YutArena.Common;
using YutArena.Managers;
using YutArena.Managers.GameProgress;

namespace YutArena.UI
{
    public sealed class GameEndImageOverlay : MonoBehaviour
    {
        public void ReturnToLobby()
        {
            LoadMenuScene("LocalLobbyScene");
        }

        public void ReturnToStart()
        {
            LoadMenuScene("Title");
        }

        private void LoadMenuScene(string sceneName)
        {
            if (!Application.CanStreamedLevelBeLoaded(sceneName))
            {
                Debug.LogError("이동할 씬이 빌드 목록에 없음: " + sceneName, this);
                return;
            }
            if (gameManager != null) gameManager.ReturnToLobby();
            Time.timeScale = 1f;
            UnityEngine.SceneManagement.SceneManager.LoadScene(sceneName);
        }

        [System.Serializable]
        private struct PlayerSource
        {
            public Image marker;
            public TMP_Text number;
            public TMP_Text characterName;
        }

        [Header("경기 정보")]
        [SerializeField] private TestGameManager gameManager;
        [SerializeField] private TestWinConditionManager winConditions;
        [SerializeField] private MapManager mapManager;
        [SerializeField] private GameModeDatabase gameModeDatabase;
        [SerializeField] private MapDatabase mapDatabase;
        [Tooltip("플레이어 패널 순서대로 연결")]
        [SerializeField] private PlayerSource[] playerSources;

        [Header("공통")]
        [SerializeField] private GameObject gameEndPanel;
        [SerializeField] private Image coverImage;
        [SerializeField] private TMP_Text gameInfoText;
        [SerializeField] private Image winnerPortrait;
        [SerializeField] private Color firstPlaceColor = new Color32(132, 90, 23, 255);

        [Header("개인전")]
        [SerializeField] private GameObject soloPanel;
        [SerializeField] private TMP_Text soloWinnerTitle;
        [SerializeField] private ResultPlayerView soloWinner;
        [SerializeField] private TMP_Text soloPlayerCountText;
        [SerializeField] private TMP_Text soloScoreTitle;
        [SerializeField] private SoloRankingRowView[] soloRankingRows;

        [Header("팀전")]
        [SerializeField] private GameObject teamPanel;
        [SerializeField] private TMP_Text winningTeamText;
        [SerializeField] private RectTransform winningTeamIdentity;
        [SerializeField] private ResultTeamView winningTeam;
        [SerializeField] private TMP_Text teamCountText;
        [SerializeField] private TMP_Text teamScoreTitle;
        [SerializeField] private TeamRankingRowView[] teamRankingRows;
        [SerializeField] private Color redTeamColor = new Color32(166, 49, 55, 255);
        [SerializeField] private Color blueTeamColor = new Color32(33, 78, 159, 255);

        private GameStartSettings Settings => (gameManager != null ? gameManager.Settings : null)
            ?? GameStartSettingsHolder.Current;

        private void OnEnable()
        {
            if (gameEndPanel != null) gameEndPanel.SetActive(false);
            else if (coverImage != null) coverImage.gameObject.SetActive(false);
            if (gameManager != null) gameManager.OnGameEnded += HandleGameEnded;
        }

        private void OnDisable()
        {
            if (gameManager != null) gameManager.OnGameEnded -= HandleGameEnded;
        }

        private void HandleGameEnded(GameResultData result)
        {
            var settings = Settings;
            if (settings == null) return;
            if (settings.isTeamMode) RefreshTeamResults(settings, result);
            else RefreshSoloResults(settings, result);
            Show();
        }

        private void SetPortrait(int person)
        {
            if (winnerPortrait == null) return;
            Sprite portrait = null;
            if (person > 0 && CharacterSelectionResult.TryGetCharacterData(person - 1, out var data))
                portrait = data.char_Icon != null ? data.char_Icon : data.panelViewImage;
            winnerPortrait.sprite = portrait;
            winnerPortrait.enabled = portrait != null;
        }

        private string Score(TeamSlot team, GameMode mode)
        {
            if (team == TeamSlot.None || winConditions == null) return "–";
            int? value = mode == GameMode.KillTheKing
                ? winConditions.KillTheKing?.GetHp(team)
                : winConditions.GetEscapeCount(team);
            return value?.ToString() ?? "–";
        }

        private static int PersonForTeam(GameStartSettings settings, TeamSlot team)
        {
            if (team != TeamSlot.None)
                for (int i = 1; i <= settings.playerCount; i++)
                    if (MatchCompositionRule.GetPersonTeamSlot(settings, (PlayerSlot)i) == team)
                        return i;
            return 0;
        }

        private void BindSolo(ResultPlayerView view, int person)
        {
            if (person <= 0 || person > playerSources.Length)
            {
                view.Hide();
                return;
            }
            var source = playerSources[person - 1];
            view.Bind(source.marker, source.number, source.number != null ? source.number.text : person + "P",
                source.characterName != null ? source.characterName.text : string.Empty);
        }

        private void RefreshSoloResults(GameStartSettings settings, GameResultData result)
        {
            int winner = result != null ? (int)result.winningPlayer : 0;
            if (winner == 0 && result != null) winner = PersonForTeam(settings, result.winningTeam);
            SetPortrait(winner);
            soloWinnerTitle.text = winner > 0 ? "1위" : string.Empty;
            BindSolo(soloWinner, winner);

            for (int rank = 0; rank < soloRankingRows.Length; rank++)
            {
                var row = soloRankingRows[rank];
                if (row == null) continue;
                int person = 0;
                if (result != null && rank < settings.playerCount)
                {
                    var team = result.finalRanking != null && rank < result.finalRanking.Count
                        ? result.finalRanking[rank] : rank == 0 ? result.winningTeam : TeamSlot.None;
                    person = PersonForTeam(settings, team);
                    if (person == 0 && rank == 0) person = winner;
                }

                row.gameObject.SetActive(person > 0);
                if (person == 0) continue;
                BindSolo(row.Player, person);
                var slot = MatchCompositionRule.GetPersonTeamSlot(settings, (PlayerSlot)person);
                row.SetResult(rank + 1, Score(slot, settings.gameMode), firstPlaceColor);
            }
        }

        private static string TeamName(TeamSlot team) => team switch
        {
            TeamSlot.TeamA => "빨강 팀",
            TeamSlot.TeamB => "파랑 팀",
            _ => string.Empty
        };

        private void RefreshTeamResults(GameStartSettings settings, GameResultData result)
        {
            var winner = result != null ? result.winningTeam : TeamSlot.None;
            string label = TeamName(winner);
            winningTeamText.text = label.Length > 0 ? label + " 승리" : string.Empty;
            bool shared = MatchCompositionRule.UsesSharedTeamCharacter(settings);
            // 한 줄은 기존 위치를 유지하고 두 줄은 카드 하단 영역의 중심에 맞춘다.
            winningTeamIdentity.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, shared ? 70f : 146f);
            SetPortrait(FillTeamPlayers(settings, winner, winningTeam, shared));

            var ranking = new List<TeamSlot>(2);
            if (result != null && result.finalRanking != null)
                foreach (var team in result.finalRanking)
                    if (team != TeamSlot.None && !ranking.Contains(team)) ranking.Add(team);
            if (ranking.Count == 0 && result != null && result.winningTeam != TeamSlot.None)
                ranking.Add(result.winningTeam);
            // 2팀 대전에서 순위 데이터가 생략된 경우 우승팀 외 참가팀을 2위로 표시
            if (ranking.Count == 1)
                for (int person = 1; person <= settings.playerCount; person++)
                {
                    var team = MatchCompositionRule.GetPersonTeamSlot(settings, (PlayerSlot)person);
                    if (team != TeamSlot.None && !ranking.Contains(team)) ranking.Add(team);
                }
            for (int i = 0; i < teamRankingRows.Length; i++)
            {
                var row = teamRankingRows[i];
                if (row == null) continue;
                row.gameObject.SetActive(i < ranking.Count);
                if (i >= ranking.Count) continue;
                var team = ranking[i];
                FillTeamPlayers(settings, team, row.Team, shared);
                row.SetResult(i + 1, Score(team, settings.gameMode), firstPlaceColor,
                    TeamName(team), team == TeamSlot.TeamA ? redTeamColor : blueTeamColor);
            }
        }

        private int FillTeamPlayers(GameStartSettings settings, TeamSlot team, ResultTeamView view, bool shared)
        {
            int representative = 0;
            int slot = 0;
            for (int person = 1; team != TeamSlot.None && person <= settings.playerCount && slot < view.Capacity; person++)
            {
                if (MatchCompositionRule.GetPersonTeamSlot(settings, (PlayerSlot)person) != team) continue;
                // 2인 1조에서도 마름모에는 캐릭터 슬롯이 아닌 참가자 번호를 표시한다.
                var character = MatchCompositionRule.GetControlledCharacter(settings, (PlayerSlot)person);
                int index = InGameUIManager.PanelIndexForCharacter(settings, (int)character);
                if (index < 0 || index >= playerSources.Length) continue;
                if (slot == 0) representative = person;
                var source = playerSources[index];
                int leader = (int)MatchCompositionRule.GetCharacterSelectionPerson(settings, character);
                string name = CharacterSelectionResult.TryGetCharacterData(leader - 1, out var selected) && selected != null
                    ? selected.char_Name : source.characterName != null ? source.characterName.text : string.Empty;
                view[slot++].Bind(source.marker, source.number, person.ToString(), name);
            }
            view.Arrange(shared, slot);
            return representative;
        }

        public void Show()
        {
            var settings = Settings;
            bool isTeam = settings != null && settings.isTeamMode;
            var header = isTeam ? teamScoreTitle : soloScoreTitle;
            if (header != null && settings != null)
                header.text = settings.gameMode == GameMode.KillTheKing ? "남은 HP"
                    : settings.gameMode == GameMode.Classic ? "완주 수" : "점수";
            if (soloPlayerCountText != null && settings != null)
                soloPlayerCountText.text = $"{settings.playerCount}명";
            if (teamCountText != null && settings != null)
            {
                var teams = new HashSet<TeamSlot>();
                for (int i = 1; i <= settings.playerCount; i++)
                {
                    var team = MatchCompositionRule.GetPersonTeamSlot(settings, (PlayerSlot)i);
                    if (team != TeamSlot.None) teams.Add(team);
                }
                teamCountText.text = $"{teams.Count}개 팀";
            }
            if (gameInfoText != null && settings != null)
            {
                var mode = gameModeDatabase != null ? gameModeDatabase.FindByMode(settings.gameMode) : null;
                string modeName = GameModeDatabase.DisplayName(settings.gameMode, mode?.modeName);
                var mapType = mapManager != null && mapManager.CurrentMap != null
                    ? mapManager.CurrentMap.mapType : settings.mapType;
                string mapName = mapType.ToString();
                if (mapDatabase != null)
                    foreach (var entry in mapDatabase.GetOrderedMaps())
                        if (entry.mapType == mapType && !string.IsNullOrWhiteSpace(entry.mapName))
                        {
                            mapName = entry.mapName;
                            break;
                        }
                gameInfoText.text = $"{modeName} / {(isTeam ? "팀전" : "개인전")} · {MapDatabase.DisplayName(mapType, mapName)} 맵";
            }
            if (teamPanel != null) teamPanel.SetActive(isTeam);
            if (soloPanel != null) soloPanel.SetActive(!isTeam);
            if (coverImage != null) coverImage.gameObject.SetActive(true);
            if (gameEndPanel != null)
            {
                gameEndPanel.transform.SetAsLastSibling();
                gameEndPanel.SetActive(true);
            }
        }
    }
}
