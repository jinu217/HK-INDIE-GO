using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using YutArena.Common;
using YutArena.Managers.GameProgress;
using YutArena.InGame;
namespace YutArena.Managers
{
    // 완주/탈출 여부를 집계해서 승리 조건을 판정. 완주 "판정"(좌표 계산 등) 자체는 보드 쪽이 하고,
    // 여기서는 TurnManager가 넘겨주는 isFinished 값만 받아서 카운트하고 승패를 확인함
    // (예전엔 BoardMoveResult를 통째로 받았는데, 영서 새 구조로 바뀌면서 TurnManager가
    //  필요한 값만 뽑아서 넘겨주는 방식으로 변경함)
    public class TestWinConditionManager : MonoBehaviour, IKtkHost
    {
        [SerializeField] private TestGameManager gameManager;
        [SerializeField] private TestTurnManager turnManager;
        [SerializeField] private TestYutRuleManager yutRuleManager; // 동점 타이브레이커 던지기용
        [SerializeField] private PlayerManager playerManager; // Classic 모드가 말 상태 직접 확인할 때 필요
        [SerializeField] private PieceMovementManager pieceMovementManager; // 참먹이 거리 계산 호출용
        // 모드별 승리 규칙 스크립트들을 인스펙터에서 드래그로 연결 (ClassicModeRule, EscapeModeRule 등)
        [SerializeField] private List<MonoBehaviour> modeRuleSources;
        // 위 목록을 "어느 모드가 어느 규칙인지" 바로 찾을 수 있게 정리해둔 표
        private Dictionary<GameMode, IGameModeRule> modeRules = new Dictionary<GameMode, IGameModeRule>();
        private GameStartSettings settings; // 대기실에서 정한 모드/목표탈출수 등을 기억해둠
        // 팀(TeamSlot)마다 지금까지 얻은 "점수"(int)를 저장하는 표
        // 기획(10/17) 이스케이프 점수제: 점수 = 탈출한 말 개수(업기면 개수만큼) + 보너스 점수
        // 이름은 예전 그대로(escapeCount)지만 내용은 점수. 목표 점수는 settings.targetEscapeCount를 그대로 씀
        private readonly Dictionary<TeamSlot, int> escapeCountByTeam = new Dictionary<TeamSlot, int>();
        // 첫 탈출 보너스를 이미 줬는지 (한 게임에 딱 한 번, 가장 먼저 탈출한 팀에게만)
        private bool firstEscapeBonusGiven;
        // 연속 탈출 보너스용: 마지막으로 득점한 팀과, 그 팀이 다른 팀 득점 없이 연달아 득점한 횟수
        private TeamSlot lastScoringTeam = TeamSlot.None;
        private int scoringStreak;
        // 기획 확인 중: 연속 득점할 때마다 매번 +1인지. false로 바꾸면 처음 연속(2연속)일 때만 +1
        private static readonly bool ConsecutiveBonusEveryTime = true;
        // ===================================================================
        // 다인전 순위 시스템용 (기획서: "최후 2인이 남을 때까지 계속 진행, 등수 표시")
        // activeTeams  = 아직 게임에서 안 빠진 팀들 (목표 달성 안 한 팀들)
        // finishedRanking = 목표를 먼저 채우고 빠진 팀들이 "빠진 순서대로" 쌓이는 리스트 (1등부터)
        // ===================================================================
        private HashSet<TeamSlot> activeTeams = new HashSet<TeamSlot>();
        private List<TeamSlot> finishedRanking = new List<TeamSlot>();
        // 팀별 완주 수가 바뀔 때마다 UI(점수판 등)에 알려주기 위한 이벤트
        public System.Action<TeamSlot, int> OnEscapeCountChanged;
        // 킬 더 킹 모드 전용 규칙 (HP, 공격 대상 등). UI는 KillTheKing.GetHp / GetAttackTarget / 이벤트를 쓰면 됨
        private KillTheKingManager killTheKing;
        public KillTheKingManager KillTheKing => killTheKing;

        // UI(점수판)가 "지금 이 팀 몇 개 탈출시켰는지" 직접 물어볼 때 씀.
        // Escape 모드는 완주한 말을 바로 대기 상태로 되돌리기 때문에, 말 상태를 다시 세는 방식으로는
        // 항상 0이 나온다 - 반드시 이 누적값을 읽어야 한다. 개인전은 팀=본인 한 명이라 그대로 개인 점수가 됨.
        public int GetEscapeCount(TeamSlot team)
            => escapeCountByTeam.TryGetValue(team, out var count) ? count : 0;
        // GameManager.StartGame()에서 호출됨. 새 게임 시작하니까 이전 판 점수 기록은 초기화
        public void Initialize(GameStartSettings gameSettings)
        {
            settings = gameSettings;
            escapeCountByTeam.Clear();
            firstEscapeBonusGiven = false;
            lastScoringTeam = TeamSlot.None;
            scoringStreak = 0;
            pendingRankGroups.Clear();
            turnLimitRanking.Clear();
            isTieBreakerActive = false;
            finishedRanking.Clear();
            leftPlayers.Clear();
            eliminatedTeams.Clear();
            // 인스펙터에 꽂아둔 모드 룰 스크립트들을 IGameModeRule로 형변환해서,
            // "이 모드는 이 룰"이라고 찾기 쉽게 표(Dictionary)로 정리해둠 (최초 1회만 하면 됨)
            if (modeRules.Count == 0 && modeRuleSources != null)
            {
                foreach (var source in modeRuleSources)
                {
                    if (source is IGameModeRule rule)
                        modeRules[rule.Mode] = rule;
                    else
                        Debug.LogWarning("TestWinConditionManager: modeRuleSources에 IGameModeRule을 구현하지 않은 항목이 있음 - " + source);
                }
            }
            // 참가자 전체(1~playerCount)를 훑으면서, 실제로 존재하는 팀들을 다 모아서 activeTeams에 넣음
            // (예: 1vs1vs1vs1이면 팀 4개, 2vs2면 팀 2개)
            activeTeams.Clear();
            for (int i = 1; i <= settings.playerCount && i <= 8; i++)
            {
                var team = MatchCompositionRule.GetPersonTeamSlot(settings, (PlayerSlot)i);
                if (team != TeamSlot.None)
                    activeTeams.Add(team);
            }
            if (killTheKing == null)
            {
                killTheKing = new KillTheKingManager(this);
                turnManager.OnRoundStarted += killTheKing.OnRoundStarted; // 아이템 생성, 아레나의 열기, 탈락자 구슬
                // 결과창 "잡기 수": 턴 알림 중 잡기를 받아서 지금 턴인 사람의 팀에 +1
                turnManager.OnTurnNotice += notice =>
                {
                    if (settings != null && settings.gameMode == GameMode.KillTheKing && notice.type == TurnNoticeType.Capture)
                        killTheKing.RecordCapture(MatchCompositionRule.GetPersonTeamSlot(settings, notice.person));
                };
            }
            // 칼·방패 생성 라운드 밸런스 칸 (Resources/KtkBalance). 인스펙터에서 바꾼 값이 다음 라운드부터 바로 적용됨
            killTheKing.Balance = Resources.Load<KtkBalanceSettings>(KtkBalanceSettings.ResourcePath);
            killTheKing.Initialize(settings, activeTeams);
            var boardItems = GetComponent<KtkBoardItemController>();
            if (settings.gameMode == GameMode.KillTheKing && boardItems == null)
                boardItems = gameObject.AddComponent<KtkBoardItemController>();
            if (boardItems != null)
                boardItems.Initialize(killTheKing, settings, playerManager, FindFirstObjectByType<MapManager>());
        }
        // TurnManager가 말 이동을 처리한 직후마다 호출해주는 함수.
        // "매 득점 시 반드시 실행", 이동이 일어날 때마다 무조건 호출됨
        // (isFinished: 이번 이동으로 완주가 발생했는지 / finishedCount: 몇 마리가 완주했는지, 업기 포함)
        public void OnPieceMoveResolved(PlayerSlot player, TeamSlot team, bool isFinished, int finishedCount)
        {
            if (!isFinished) return; // 완주가 아니면 여기서 할 일 없음
            // 킬 더 킹: 점수 대신 공격 대상 HP를 깎음
            if (settings.gameMode == GameMode.KillTheKing)
            {
                var swords = new List<KtkSword>();
                var shields = new List<KtkShield>();
                if (playerManager != null)
                    foreach (var owner in playerManager.ActivePlayers)
                    {
                        if (MatchCompositionRule.GetTeamSlot(settings, (PlayerSlot)owner.PlayerId) != team) continue;
                        foreach (var piece in owner.RuntimeData.Pieces)
                        {
                            if (!piece.IsFinished) continue;
                            swords.AddRange(piece.KtkItems.Swords);
                            shields.AddRange(piece.KtkItems.Shields);
                            piece.KtkItems.Clear();
                        }
                    }
                killTheKing.OnEscape(team, finishedCount, swords, shields);
                return;
            }
            int bonus = GetEscapeBonus(team);
            AddEscapeCount(team, finishedCount + bonus); // 탈출한 말 개수 + 보너스 = 이번에 얻은 점수
            if (settings.gameMode == GameMode.Escape)
                QaDebugLog.Event($"[탈출] {player}/{team} | 실제 말 수={finishedCount}, 보너스={bonus}, 점수={GetEscapeCount(team)}/{settings.targetEscapeCount}");
            else
                QaDebugLog.Event($"[완주 판정] {player}/{team} | 이번 완주 말 수={finishedCount}");
            CheckWinCondition(team); // 점수 올랐으니 승리 조건 채웠는지 바로 확인
        }
        // ===================================================================
        // 이스케이프 보너스 점수 계산 (클래식 등 다른 모드는 0점)
        // 1. 첫 탈출 보너스: 게임에서 가장 먼저 탈출한 팀 +1 (업어서 2개 첫 탈출이면 2+1=3점)
        // 2. 연속 탈출 보너스: 다른 팀이 득점하기 전에 같은 팀이 또 득점하면 +1
        //    (턴이 달라도 연속으로 침. 업어서 여러 개가 한 번에 탈출한 건 득점 1번으로 셈 = "업기가 아닌 연속")
        //    예: 1P 탈출 -> 1P 탈출(+1) -> 1P 탈출(+1) -> 2P 탈출(연속 끊김) -> 1P 탈출(보너스 없음)
        // ===================================================================
        private int GetEscapeBonus(TeamSlot team)
        {
            if (settings == null || settings.gameMode != GameMode.Escape) return 0;

            int bonus = 0;
            if (!firstEscapeBonusGiven)
            {
                firstEscapeBonusGiven = true;
                bonus += 1;
                QaDebugLog.Event("[점수] " + team + " 첫 탈출 보너스 +1");
            }

            scoringStreak = team == lastScoringTeam ? scoringStreak + 1 : 1;
            lastScoringTeam = team;
            if (scoringStreak >= 2 && (ConsecutiveBonusEveryTime || scoringStreak == 2))
            {
                bonus += 1;
                QaDebugLog.Event("[점수] " + team + " 연속 탈출 보너스 +1 (" + scoringStreak + "연속)");
            }
            return bonus;
        }
        // 특정 팀의 점수를 amount만큼 늘리고 바뀐 값을 알려주는 함수
        private void AddEscapeCount(TeamSlot team, int amount)
        {
            if (!escapeCountByTeam.ContainsKey(team)) escapeCountByTeam[team] = 0;
            escapeCountByTeam[team] += amount;
            OnEscapeCountChanged?.Invoke(team, escapeCountByTeam[team]);
        }
        // 지금 카운트를 기준으로 이 팀이 승리 조건을 만족했는지 확인
        // if/else로 모드별 계산을 직접 하지 않고, 지금 모드에 맞는 룰(IGameModeRule)을 찾아서 그쪽에 물어봄
        private void CheckWinCondition(TeamSlot team)
        {
            if (settings == null) return;
            if (!modeRules.TryGetValue(settings.gameMode, out var rule))
            {
                Debug.LogWarning("TestWinConditionManager: " + settings.gameMode + " 모드에 연결된 룰이 없음");
                return;
            }
            bool won = rule.CheckWin(team, escapeCountByTeam, settings, playerManager); //  playerManager도 같이 넘김 (Classic 모드가 말 상태 직접 확인하려고 필요해짐)
            if (won)
                HandleTeamFinished(team); // 예전엔 여기서 바로 Declare 했는데, 다인전 순위 처리를 위해 분리
        }
        // ===================================================================
        // 목표를 채운 팀이 나왔을 때: "이게 게임을 완전히 끝낼 상황인지, 아니면 이 팀만 빠지고
        // 계속 진행할 상황인지"를 판단하는 함수 (다인전 순위 시스템)
        // ===================================================================
        private void HandleTeamFinished(TeamSlot team)
        {
            if (!activeTeams.Contains(team)) return; // 이미 처리된 팀이면 무시
            // 이스케이프: 필요 점수를 먼저 채운 팀이 1등, 게임은 바로 끝.
            // 남은 팀의 2·3·4등은 턴 끝 순위 룰(점수 -> 참먹이 거리 -> 동점이면 타이브레이커)로 정함
            // (클래식은 공식 룰처럼 아래에서 꼴등까지 계속 진행)
            if (settings.gameMode == GameMode.Escape)
            {
                finishedRanking.Add(team);
                activeTeams.Remove(team);
                QaDebugLog.Event("[순위 판정] " + team + " 필요 점수 달성으로 1등, 남은 팀 순위 판정 시작");
                turnManager.NotifyGameEnded(); // 타이브레이커가 끝날 때까지 턴 진행 멈춤
                RankRemainingTeams(GameResultType.TeamWin);
                return;
            }
            if (activeTeams.Count <= 2)
            {
                // 남은 팀이 2개 이하 -> 이게 사실상 마지막 대결. 여기서 진짜로 게임을 끝냄
                Declare(team);
            }
            else
            {
                // 아직 3팀 이상 남음 -> 이 팀은 순위만 기록하고, 게임은 계속 진행
                finishedRanking.Add(team);
                activeTeams.Remove(team);
                // 턴 순서에서 이 팀 플레이어들을 빼달라고 TurnManager한테 부탁
                turnManager.RemovePlayersOfTeam(team, settings);
                ClearBoardPiecesOfTeam(team);
                QaDebugLog.Event(team + " 목표 달성! " + finishedRanking.Count + "등으로 기록, 남은 " + activeTeams.Count + "팀으로 게임 계속");
            }
        }
        // ===================================================================
        // 버그 수정: 게임에서 빠진 팀(순위 확정/탈주)의 말이 판 위에 그대로 남아서,
        // 남은 사람들이 그 말을 잡고 보너스 던지기를 받거나 길을 막는 문제가 있었음.
        // 빠지는 순간 그 팀 말을 전부 대기 상태로 되돌려 판에서 내림 (업기/상태이상도 같이 정리됨)
        // 게임이 완전히 끝날 때(Declare)는 결과 화면에서 판이 그대로 보이게 안 치움
        // ===================================================================
        private void ClearBoardPiecesOfTeam(TeamSlot team)
        {
            // 말은 캐릭터 소유라 캐릭터 수만큼 훑음 (2인 1조 = 2, 그 외 = 인원수)
            for (int i = 1; i <= MatchCompositionRule.GetCharacterCount(settings) && i <= 8; i++)
            {
                if (MatchCompositionRule.GetTeamSlot(settings, (PlayerSlot)i) != team) continue;
                if (!playerManager.TryGetPlayer(i, out var player)) continue;

                // 판 위 말만 내림 (클래식은 골인한 말이 Goal 로 남아야 해서 건드리지 않음)
                foreach (var piece in player.RuntimeData.Pieces)
                    if (piece.State == PieceState.InBoard)
                        piece.Reset();
            }
        }
        // 승리를 확정짓고 TurnManager, GameManager에 알리는 함수 (진짜로 게임이 끝날 때만 호출됨)
        // resultType을 매개변수로 받게 함 (기본값 TeamWin) - 항복/탈주로 끝난 경우 Surrender로 구분하기 위함
        // orderedActiveTeams: 턴 수가 다 돼서 끝날 때, 남은 팀들을 점수/거리/타이브레이커로 줄 세운 순위 (null이면 예전 방식)
        private void Declare(TeamSlot winningTeam, GameResultType resultType = GameResultType.TeamWin,
            List<TeamSlot> orderedActiveTeams = null)
        {
            turnManager.NotifyGameEnded();
            // 최종 순위 구성: 먼저 빠진 팀들(finishedRanking, 완주로 먼저 끝난 순) 뒤에 -> 이번 승자
            // -> 마지막까지 남았던 나머지 팀 -> 맨 끝에 탈주로 탈락한 팀들(나중에 나간 팀일수록 그나마 나은 등수)
            var finalRanking = new List<TeamSlot>(finishedRanking);
            if (orderedActiveTeams != null)
            {
                finalRanking.AddRange(orderedActiveTeams);
            }
            else
            {
                finalRanking.Add(winningTeam);
                foreach (var t in activeTeams)
                {
                    if (t != winningTeam)
                        finalRanking.Add(t); // 마지막 대결에서 진 팀 (꼴찌 후보)
                }
            }
            // eliminatedTeams는 먼저 나간 팀이 리스트 앞쪽에 쌓여있으므로, 뒤집어서 붙이면 "가장 먼저 나간 팀이 제일 마지막(꼴찌)"가 됨
            for (int i = eliminatedTeams.Count - 1; i >= 0; i--)
                finalRanking.Add(eliminatedTeams[i]);

            // 버그 수정: 다인전(3팀 이상)에서 어떤 팀이 먼저 완주해서 finishedRanking에 먼저 들어가 있으면,
            // 그 팀이 finalRanking의 진짜 1등인데 - "승자"로 표시되는 값(winningTeam)에는 그거랑 상관없이
            // 그냥 이 Declare() 호출을 유발한(=마지막까지 남았던 대결의) 팀만 들어가고 있었음.
            // 1:1이나 팀이 2개뿐인 대전은 finishedRanking이 항상 비어있어서 결과가 똑같고(동작 그대로),
            // 3팀 이상 다인전일 때만 "화면에 표시될 승자"가 실제 1등과 맞게 바로잡힘.
            TeamSlot displayedWinner = finalRanking.Count > 0 ? finalRanking[0] : winningTeam;

            var result = new GameResultData
            {
                resultType = resultType,
                winningTeam = displayedWinner,
                winningPlayer = FindSoloWinningPlayer(displayedWinner), // displayedWinner 소속이 1명뿐이면(개인전) 그 사람을, 팀전이면 None을 채움
                finalRanking = finalRanking
            };
            QaDebugLog.Event("[승리확정] winningTeam=" + displayedWinner + " / winningPlayer=" + result.winningPlayer +
                " / settings.matchComposition=" + settings.matchComposition + " / settings.playerCount=" + settings.playerCount); // 확인용 로그
            QaDebugLog.Event("[최종 순위] " + string.Join(" → ", finalRanking.Select((t, i) => (i + 1) + "등 " + t)) +
                " (종료 이유 " + resultType + ")"); // 결과창에 넘기는 순위 확인용
            gameManager.EndGame(result);
        }
        // ===================================================================
        // winningTeam 소속 플레이어를 세어봐서, 딱 1명이면 개인전으로 판단하고 그 사람을 반환.
        // 팀전(소속 2명 이상)이면 PlayerSlot.None을 반환함 (winningPlayer는 개인전 전용 필드라서)
        // UI가 결과창에서 "OO님 승리"(개인전) 표시를 할지 "TeamA 승리"(팀전) 표시를 할지 구분할 때 씀
        // ===================================================================
        private PlayerSlot FindSoloWinningPlayer(TeamSlot winningTeam)
        {
            PlayerSlot found = PlayerSlot.None;
            int memberCount = 0;
            for (int i = 1; i <= settings.playerCount && i <= 8; i++)
            {
                var p = (PlayerSlot)i;
                if (MatchCompositionRule.GetPersonTeamSlot(settings, p) != winningTeam) continue;
                memberCount++;
                found = p;
            }
            return memberCount == 1 ? found : PlayerSlot.None;
        }
        // ===================================================================
        //  항복/탈주 처리 (팀전 기획 10번)
        // - 누가 나가거나 항복하면 그 사람의 팀이 바로 탈락 (팀전도 팀원 한 명이 나가면 팀 항복)
        //   "남은 1명만으로 게임을 계속하는 경우는 없다" → 예전의 "이어하시겠습니까" 확인은 없앰
        // - 남은 팀이 하나면 그 팀 승리 (1vs1, 2vs2)
        // - 개인전 다인전(3팀 이상)은 순위만 기록하고 나머지끼리 계속 진행
        // (온라인 연결 끊김 1분 대기 팝업은 온라인 기능이 나올 때 이 함수 앞단에서 처리)
        // ===================================================================
        // 나간 사람들을 기록해둠 (같은 사람이 중복으로 나갔다고 처리되는 거 방지)
        private readonly HashSet<PlayerSlot> leftPlayers = new HashSet<PlayerSlot>();
        // 탈주로 완전히 탈락한 팀들 (나간 순서대로 쌓임, finishedRanking과 별개 - 탈락은 낮은 등수라서)
        private readonly List<TeamSlot> eliminatedTeams = new List<TeamSlot>();
        // UI(인게임 [게임 종료] 버튼, 또는 네트워크 이탈 감지 코드)가 "이 플레이어가 나갔다/항복했다"고 알려줄 때 호출
        public void HandlePlayerLeft(PlayerSlot leavingPlayer)
        {
            if (settings == null) return;
            if (leftPlayers.Contains(leavingPlayer)) return; // 이미 처리한 사람이면 무시 (중복 방지)
            leftPlayers.Add(leavingPlayer);
            HandleTeamEliminated(MatchCompositionRule.GetPersonTeamSlot(settings, leavingPlayer)); // 나가는 건 사람(1P~4P)
        }
        // 팀이 완전히 탈락했을 때(팀원 중 누구든 나가거나 항복) 처리
        private void HandleTeamEliminated(TeamSlot team)
        {
            if (!activeTeams.Contains(team)) return; // 이미 처리된 팀이면 무시
            if (isTieBreakerActive)
            {
                RemoveTeamFromTieBreaker(team);
                return;
            }
            if (activeTeams.Count <= 2)
            {
                // 남은 팀이 나 말고 하나뿐 -> 그 팀이 자동 승리 (1vs1 즉시패배가 여기 해당)
                TeamSlot winner = TeamSlot.None;
                foreach (var t in activeTeams)
                {
                    if (t != team) winner = t;
                }
                activeTeams.Remove(team);
                eliminatedTeams.Add(team); // 버그 수정: 마지막에 나간 팀이 결과창 순위(finalRanking)에서 빠졌음
                if (winner != TeamSlot.None)
                    Declare(winner, GameResultType.Surrender);
            }
            else
            {
                // 다인전에서 이 팀만 탈락, 나머지는 자동으로 계속 진행 (팝업 없이)
                eliminatedTeams.Add(team);
                activeTeams.Remove(team);
                turnManager.RemovePlayersOfTeam(team, settings); // 남은 팀원(있다면)도 마저 순서에서 제거
                ClearBoardPiecesOfTeam(team);
                QaDebugLog.Event(team + " 탈주로 탈락. 남은 " + activeTeams.Count + "팀으로 게임 계속");
                turnManager.EndTurnIfCurrentPlayerOutOfTurnOrder(); // 버그 수정: 자기 차례에 나가면 시간이 다 될 때까지 턴이 안 넘어갔음
            }
        }

        // ---- 킬 더 킹(KillTheKingManager)이 기존 흐름을 다시 부를 때 쓰는 입구 (IKtkHost) ----
        bool IKtkHost.IsTeamActive(TeamSlot team) => activeTeams.Contains(team);
        int IKtkHost.ActiveTeamCount => activeTeams.Count;
        TeamSlot IKtkHost.FirstActiveTeam => activeTeams.Count > 0 ? activeTeams.First() : TeamSlot.None;
        IReadOnlyList<PlayerSlot> IKtkHost.TurnOrder => turnManager.TurnOrder.order;

        // HP 0 탈락: 게임에서 빼고(턴 순서에서 제거) 판 위 말을 내림. 승리 여부는 KillTheKingManager가 판단
        // (기획: 순위 없이 1등과 나머지 -> eliminatedTeams에 쌓아 결과창 "나머지"로 넘김)
        void IKtkHost.EliminateTeam(TeamSlot team)
        {
            if (!activeTeams.Remove(team)) return;
            eliminatedTeams.Add(team);
            turnManager.RemovePlayersOfTeam(team, settings);
            ClearBoardPiecesOfTeam(team);
        }

        void IKtkHost.DeclareWinner(TeamSlot winner, GameResultType resultType)
        {
            Declare(winner, resultType, new List<TeamSlot> { winner });
        }

        // 킬 더 킹 자동 테스트: 진짜 게임은 안 건드리고 가짜 게임에서 규칙만 확인 (플레이 안 해도 됨)
        [ContextMenu("테스트: 킬 더 킹 자동 확인 - 데미지·방패·탈락")]
        public void TestKtkAutoCombat() => KtkSelfTest.RunCombatTests();
        [ContextMenu("테스트: 킬 더 킹 자동 확인 - 아이템 생성·아레나의 열기·서든데스")]
        public void TestKtkAutoItems() => KtkSelfTest.RunItemTests();
        [ContextMenu("테스트: 킬 더 킹 자동 확인 - 결과 통계·탈락자 능력")]
        public void TestKtkAutoStatsAndGhost() => KtkSelfTest.RunStatsAndGhostTests();

        // 테스트용: 판을 한 바퀴 안 돌아도 지금 턴인 팀이 말 1개를 탈출시킨 것처럼 데미지를 줌
        [ContextMenu("테스트: 킬 더 킹 지금 팀 탈출 데미지 1")]
        public void TestKillTheKingEscapeDamage()
        {
            if (settings == null || settings.gameMode != GameMode.KillTheKing || turnManager.CurrentTurn == null) return;
            OnPieceMoveResolved(turnManager.CurrentTurn.currentPlayer, turnManager.CurrentTurn.currentTeam, true, 1);
        }

        // 테스트용: 제한 턴까지 안 기다리고 바로 제한 턴 종료 처리
        // 킬 더 킹: HP 동시 감소 -> 1등 or 서든데스 / 이스케이프: 점수 -> 참먹이 거리 -> 동점이면 타이브레이커
        // (이스케이프는 시작하자마자 누르면 전원 0점·판 위 말 없음이라 바로 타이브레이커로 감)
        [ContextMenu("테스트: 제한 턴 종료 (킬 더 킹·이스케이프)")]
        public void TestKillTheKingTurnLimit()
        {
            if (settings == null ||
                (settings.gameMode != GameMode.KillTheKing && settings.gameMode != GameMode.Escape)) return;
            if (turnManager.CurrentTurn == null || turnManager.CurrentTurn.isGameEnded) return; // 이미 끝났으면 무시
            HandleTimeLimitReached();
        }

        // 테스트용: 나가기 버튼이 아직 없어서, 지금 차례인 사람이 나간 것처럼 처리 (모든 모드, 타이브레이커 중에도 됨)
        // (3팀 이상 남았으면 게임은 계속되고, 바로 다음 사람 차례로 넘어감)
        [ContextMenu("테스트: 지금 차례인 사람 나가기")]
        public void TestCurrentPlayerLeave()
        {
            if (settings == null || turnManager.CurrentTurn == null) return;
            if (turnManager.CurrentTurn.isGameEnded && !isTieBreakerActive) return; // 이미 끝난 게임이면 무시
            HandlePlayerLeft(turnManager.CurrentPerson);
        }

        [ContextMenu("테스트: 킬 더 킹 상태 출력 (HP, 대상, 방패 효과)")]
        public void TestKillTheKingLogState() { if (IsKillTheKingTest()) killTheKing.LogState(); }

        // 테스트용 방패 효과 넣기 (아이템 획득이 생기기 전까지). "지금 팀" = 지금 턴인 팀, "대상 팀" = 지금 팀의 공격 대상
        [ContextMenu("테스트: 킬 더 킹 지금 팀에 일반 방패")] public void TestKtkMyNormalShield() => AddTestShield(false, KtkShield.Normal);
        [ContextMenu("테스트: 킬 더 킹 지금 팀에 가시 방패")] public void TestKtkMyThornShield() => AddTestShield(false, KtkShield.Thorn);
        [ContextMenu("테스트: 킬 더 킹 지금 팀에 반사의 거울")] public void TestKtkMyMirrorShield() => AddTestShield(false, KtkShield.Mirror);
        [ContextMenu("테스트: 킬 더 킹 대상 팀에 일반 방패")] public void TestKtkTargetNormalShield() => AddTestShield(true, KtkShield.Normal);
        [ContextMenu("테스트: 킬 더 킹 대상 팀에 가시 방패")] public void TestKtkTargetThornShield() => AddTestShield(true, KtkShield.Thorn);
        [ContextMenu("테스트: 킬 더 킹 대상 팀에 반사의 거울")] public void TestKtkTargetMirrorShield() => AddTestShield(true, KtkShield.Mirror);

        // 테스트용 칼: 다음 탈출 한 번에만 붙음
        [ContextMenu("테스트: 킬 더 킹 다음 탈출에 일반 검")] public void TestKtkNormalSword() => AddTestSword(KtkSword.Normal);
        [ContextMenu("테스트: 킬 더 킹 다음 탈출에 쌍검")] public void TestKtkTwinSword() => AddTestSword(KtkSword.Twin);
        [ContextMenu("테스트: 킬 더 킹 다음 탈출에 흡혈 검")] public void TestKtkVampireSword() => AddTestSword(KtkSword.Vampire);
        [ContextMenu("테스트: 킬 더 킹 다음 탈출에 마검")] public void TestKtkDemonSword() => AddTestSword(KtkSword.Demon);

        // 테스트용 아이템 생성 타이머: 보드 연결 전이라 "먹음"을 직접 눌러주고, 라운드는 시작 처리만 넘겨봄
        [ContextMenu("테스트: 킬 더 킹 다음 라운드 시작 처리 (아이템 생성 확인)")]
        public void TestKtkNextRound() { if (IsKillTheKingTest()) { killTheKing.TestStartNextRound(); killTheKing.LogState(); } }
        [ContextMenu("테스트: 킬 더 킹 보드 위 칼 먹음")] public void TestKtkPickSword() { if (IsKillTheKingTest()) killTheKing.NotifySwordPickedUp(); }
        [ContextMenu("테스트: 킬 더 킹 보드 위 방패 먹음")] public void TestKtkPickShield() { if (IsKillTheKingTest()) killTheKing.NotifyShieldPickedUp(); }
        [ContextMenu("테스트: 킬 더 킹 아레나의 열기 바로 시작")] public void TestKtkArenaHeat() { if (IsKillTheKingTest()) killTheKing.TestStartArenaHeat(); }

        // 테스트용 탈락자 능력: 첫 번째로 탈락한 사람이 씀 (쓰는 화면은 기획서도 "추후 작업")
        [ContextMenu("테스트: 킬 더 킹 탈락자 능력 - 저주")] public void TestKtkCurse() => TestGhost(KtkGhostAbility.Curse);
        [ContextMenu("테스트: 킬 더 킹 탈락자 능력 - 영혼 주입")] public void TestKtkSoul() => TestGhost(KtkGhostAbility.SoulInfusion);
        [ContextMenu("테스트: 킬 더 킹 탈락자 능력 - 죽은 자의 염원")] public void TestKtkDeadWish() => TestGhost(KtkGhostAbility.DeadWish);

        private void TestGhost(KtkGhostAbility ability)
        {
            if (!IsKillTheKingTest()) return;
            killTheKing.TryUseGhostAbility(killTheKing.FirstEliminatedTeam, ability, out _);
            killTheKing.LogState();
        }

        private bool IsKillTheKingTest() => settings != null && settings.gameMode == GameMode.KillTheKing && turnManager.CurrentTurn != null;

        private void AddTestShield(bool toTarget, KtkShield shield)
        {
            if (!IsKillTheKingTest()) return;
            TeamSlot team = turnManager.CurrentTurn.currentTeam;
            if (toTarget) team = killTheKing.GetAttackTarget(team);
            killTheKing.AddShieldEffect(team, shield);
        }

        private void AddTestSword(KtkSword sword)
        {
            if (IsKillTheKingTest()) killTheKing.AddTestSwordForNextEscape(sword);
        }
        // ===================================================================
        //  Escape 승리조건 2번 (기획 10/17): 지정 턴 수의 마지막 플레이어 턴이 끝났을 때 순위 결정
        //  (TurnManager가 라운드가 maxTurnCount를 넘는 순간 호출. 함수 이름은 예전 "제한시간" 그대로 둠)
        // 남은 팀들을 1단계: 점수 높은 순 -> 2단계: 참먹이에 가장 가까운 말 기준 가까운 순으로 줄 세우고,
        // 3단계: 점수/거리까지 같은 팀끼리는 [윷 던지기] 타이브레이커로 순위를 가림
        //   - 개인전: 동률인 플레이어만 던짐 / 팀전: 동률 팀 플레이어 전부 던지고 합산
        //   - 동점 묶음이 여러 개면 높은 순위 묶음부터 차례로 진행
        // 먼저 목표 점수를 채운 팀(finishedRanking)은 이미 1등으로 정해져 있어서 그 앞에 그대로 둠
        // ===================================================================
        // 2·3·4등 동점도 타이브레이커로 가림 (기획 확정). false로 바꾸면 1등 묶음만 타이브레이커,
        // 나머지 동점은 플레이어 번호 순서대로 둠
        private static readonly bool TieBreakAllRanks = true;
        // 순위가 다 정해졌을 때 결과에 넣을 종료 이유 (턴 끝 = TimeOver, 필요 점수 달성 = TeamWin)
        private GameResultType rankingEndType = GameResultType.TimeOver;

        // 아직 순위가 안 정해진 동점 묶음들 (앞쪽일수록 높은 순위). 맨 앞부터 하나씩 꺼내서 처리함
        private readonly List<List<TeamSlot>> pendingRankGroups = new List<List<TeamSlot>>();
        // 턴 수 도달로 순위가 정해진 남은 팀들 (높은 순위부터 쌓임)
        private readonly List<TeamSlot> turnLimitRanking = new List<TeamSlot>();

        public void HandleTimeLimitReached()
        {
            if (settings == null) return;
            // 클래식은 최대 턴 없음
            if (settings.gameMode == GameMode.Classic) return;
            // 킬 더 킹: HP 동시 감소 -> 1등 or 서든데스
            if (settings.gameMode == GameMode.KillTheKing)
            {
                killTheKing.OnTurnLimitReached();
                return;
            }
            if (settings.gameMode != GameMode.Escape)
            {
                Debug.LogWarning("TestWinConditionManager: " + settings.gameMode + " 턴 제한 승부 미구현");
                return;
            }
            QaDebugLog.Event("[승리조건2] " + settings.gameMode + " 턴 수 도달, 순위 판정 시작"); // 확인용 로그

            // 버그 수정: 예전엔 타이브레이커를 시작해도 턴이 멈추지 않아서 바로 다음 턴이 시작됐음.
            // 순위가 다 정해질 때까지 턴 진행을 먼저 멈춤 (타이브레이커 결과가 나올 때까지 이 상태로 대기)
            turnManager.NotifyGameEnded();
            RankRemainingTeams(GameResultType.TimeOver);
        }

        // 아직 게임에 남은 팀들(activeTeams)의 순위를 정함. 턴 끝, 이스케이프 1등 확정 후 둘 다 여기로 옴
        private void RankRemainingTeams(GameResultType endType)
        {
            rankingEndType = endType;

            // 1·2단계: 점수 높은 순, 같으면 참먹이 가까운 순
            // (OrderBy는 값이 같으면 원래 순서를 유지 -> 동점일 때 기본 순서는 플레이어 번호 순)
            var teams = GetActiveTeamsInPlayerOrder();
            var distanceByTeam = new Dictionary<TeamSlot, int>();
            foreach (var team in teams)
                distanceByTeam[team] = GetClosestDistanceToGoal(team);
            var sorted = teams
                .OrderByDescending(t => GetEscapeCount(t))
                .ThenBy(t => distanceByTeam[t])
                .ToList();

            foreach (var team in sorted)
                QaDebugLog.Event("[순위 판정] " + team + " 점수 " + GetEscapeCount(team) + " / 참먹이 거리 " +
                    (distanceByTeam[team] == int.MaxValue ? "판 위 말 없음" : distanceByTeam[team] + "칸"));

            // 점수와 거리가 둘 다 같은 팀끼리 한 묶음으로 나눔 (혼자면 1팀짜리 묶음)
            pendingRankGroups.Clear();
            turnLimitRanking.Clear();
            foreach (var team in sorted)
            {
                var lastGroup = pendingRankGroups.Count > 0 ? pendingRankGroups[pendingRankGroups.Count - 1] : null;
                if (lastGroup != null &&
                    GetEscapeCount(lastGroup[0]) == GetEscapeCount(team) &&
                    distanceByTeam[lastGroup[0]] == distanceByTeam[team])
                    lastGroup.Add(team);
                else
                    pendingRankGroups.Add(new List<TeamSlot> { team });
            }

            ProcessNextRankGroup();
        }

        // 남은 묶음을 높은 순위부터 하나씩 처리. 혼자인 묶음은 바로 순위 확정,
        // 동점 묶음은 타이브레이커를 시작하고, 결과(RequestTieBreakerThrow)가 나오면 다시 여기로 돌아옴
        private void ProcessNextRankGroup()
        {
            while (pendingRankGroups.Count > 0)
            {
                var group = pendingRankGroups[0];
                bool decidesWinner = finishedRanking.Count == 0 && turnLimitRanking.Count == 0; // 1등 결정 묶음인지
                if (group.Count > 1 && (TieBreakAllRanks || decidesWinner))
                {
                    // 3단계: 타이브레이커 던지기 - 자동 계산이 아니라 대상 플레이어들이 실제로
                    // [던지기] 버튼을 눌러서 진행함. 여기서는 "누가 던져야 하는지" 세팅만 하고 대기
                    StartTieBreakerRound(group);
                    return;
                }
                turnLimitRanking.AddRange(group);
                pendingRankGroups.RemoveAt(0);
            }

            // 모든 순위가 정해짐 -> 게임 종료
            // (타이브레이커 중에 남은 팀이 전부 나가면 turnLimitRanking이 비고, 먼저 1등한 팀만 남을 수 있음)
            if (turnLimitRanking.Count == 0 && finishedRanking.Count == 0) return; // 방어 처리 (남은 팀이 없을 수는 없음)
            QaDebugLog.Event("[순위 판정] 순위 확정: " + string.Join(" > ", turnLimitRanking));
            Declare(turnLimitRanking.Count > 0 ? turnLimitRanking[0] : finishedRanking[0],
                rankingEndType, new List<TeamSlot>(turnLimitRanking));
        }

        // ===================================================================
        // 타이브레이커 진행 상태
        // isTieBreakerActive     = 지금 타이브레이커 진행 중인지
        // tieBreakerPendingPlayers = 이번 라운드에서 아직 안 던진 사람들
        // tieBreakerResults      = 이번 라운드에서 이미 던진 사람들의 결과
        // tieBreakerTeams        = 지금 겨루고 있는 팀들 (동점이면 다음 라운드에 이 중 일부로 좁혀짐)
        // ===================================================================
        private bool isTieBreakerActive = false;
        private List<PlayerSlot> tieBreakerPendingPlayers = new List<PlayerSlot>();
        private Dictionary<PlayerSlot, YutResult> tieBreakerResults = new Dictionary<PlayerSlot, YutResult>();
        private List<TeamSlot> tieBreakerTeams = new List<TeamSlot>();

        // UI가 확인: 지금 타이브레이커 중인지, 이번 라운드에 아직 안 던진 사람이 누구인지
        // (타이브레이커 중엔 던지기 버튼이 TurnManager가 아니라 RequestTieBreakerThrow(플레이어)를 불러야 함)
        public bool IsTieBreakerActive => isTieBreakerActive;
        public IReadOnlyList<PlayerSlot> TieBreakerPendingPlayers => tieBreakerPendingPlayers;

        // UI가 구독: 타이브레이커가 시작될 때(또는 재던지기로 다음 라운드 시작될 때) 방송
        // 매개변수: 지금 겨루는 팀들, 이번 라운드에 던져야 할 사람들
        public System.Action<List<TeamSlot>, List<PlayerSlot>> OnTieBreakerRoundStarted;
        // UI가 구독: 타이브레이커에서 누가 무엇을 던졌는지 (결과 표시용)
        public System.Action<PlayerSlot, YutResult> OnTieBreakerThrown;

        // 동점팀들을 받아서, 그 팀 소속 플레이어 전원을 "던져야 할 사람" 목록으로 세팅하고 대기 상태로 만듦
        private void StartTieBreakerRound(List<TeamSlot> tiedTeams)
        {
            isTieBreakerActive = true;
            tieBreakerTeams = new List<TeamSlot>(tiedTeams);
            tieBreakerResults.Clear();
            tieBreakerPendingPlayers = new List<PlayerSlot>();
            for (int i = 1; i <= settings.playerCount && i <= 8; i++)
            {
                var p = (PlayerSlot)i;
                if (tiedTeams.Contains(MatchCompositionRule.GetPersonTeamSlot(settings, p))) // 던지는 건 사람(2인 1조도 4명 다)
                    tieBreakerPendingPlayers.Add(p);
            }
            int rank = finishedRanking.Count + turnLimitRanking.Count + 1; // 이번 묶음이 몇 등 자리를 다투는지
            QaDebugLog.Event("[타이브레이커] " + rank + "등 결정전 시작! 대상 팀: " + string.Join(", ", tiedTeams) +
                " / 던져야 할 사람: " + string.Join(", ", tieBreakerPendingPlayers));
            OnTieBreakerRoundStarted?.Invoke(new List<TeamSlot>(tiedTeams), new List<PlayerSlot>(tieBreakerPendingPlayers));
            // 첫 번째로 던질 사람 차례로 바꾸고 [던지기 대기] -> 던지기 버튼이 다시 켜짐
            if (tieBreakerPendingPlayers.Count > 0)
                turnManager.BeginTieBreakerThrow(tieBreakerPendingPlayers[0]);
        }

        // 테스트용: 인스펙터 우클릭으로, 지금 타이브레이커에서 "아직 안 던진 사람 중 첫 번째"를 대신 던지게 함
        // 우클릭 여러 번 누르면 한 명씩 순서대로 다 던져지고, 전원 다 던지면 자동으로 결과까지 나옴
        [ContextMenu("테스트: 타이브레이커 던지기 (다음 사람)")]
        public void TestRequestTieBreakerThrow()
        {
            if (!isTieBreakerActive || tieBreakerPendingPlayers.Count == 0)
            {
                Debug.LogWarning("지금 타이브레이커 진행 중이 아니거나, 던질 사람이 없음");
                return;
            }
            RequestTieBreakerThrow(tieBreakerPendingPlayers[0]);
        }

        // ===================================================================
        // UI '던지기' 버튼이 타이브레이커 중에 호출하는 함수. 지금 던져야 할 사람 목록에
        // 있는 사람만 던질 수 있음. 전원 다 던지면 자동으로 팀별 합산 -> 순위 결정 (또는 재던지기)까지 진행
        // ===================================================================
        public void RequestTieBreakerThrow(PlayerSlot player)
        {
            if (!isTieBreakerActive)
            {
                Debug.LogWarning("TestWinConditionManager: 타이브레이커 진행 중이 아닌데 던지기 요청이 옴");
                return;
            }
            if (!tieBreakerPendingPlayers.Contains(player))
            {
                Debug.LogWarning("TestWinConditionManager: " + player + "는 지금 타이브레이커에서 던질 차례가 아님");
                return;
            }

            YutResult result = yutRuleManager.ThrowForTieBreaker(); // 낙 없는 전용 확률표 사용
            tieBreakerResults[player] = result;
            tieBreakerPendingPlayers.Remove(player);
            QaDebugLog.Event("[타이브레이커] " + player + " 던짐 → " + result +
                " (남은 사람: " + tieBreakerPendingPlayers.Count + "명)");
            OnTieBreakerThrown?.Invoke(player, result);
            turnManager.ShowTieBreakerThrow(result); // 평소처럼 윷 던지는 연출·소리

            if (tieBreakerPendingPlayers.Count > 0) // 아직 다른 사람이 안 던졌으면 다음 사람 차례로 넘기고 대기
            {
                turnManager.BeginTieBreakerThrow(tieBreakerPendingPlayers[0]);
                return;
            }

            // 전원 다 던짐: 마지막 윷이 떨어지는 걸 보여준 뒤 합산 (바로 하면 연출 도중에 결과 화면이 뜸)
            StartCoroutine(FinishTieBreakerRoundAfterLanding());
        }

        // ===================================================================
        // 타이브레이커 중에 나간 팀 처리 (HandleTeamEliminated가 부름)
        // 버그 수정: 나간 사람이 "던질 사람" 목록에 그대로 남아서, 아무도 못 던지고 게임이 멈췄음.
        // -> 나간 팀은 꼴찌 쪽으로 보내고, 남은 팀끼리 이어서 던짐. 겨룰 상대가 없으면 바로 순위 확정
        // (이미 순위가 정해진 팀이 나간 거면 그 순위 그대로 둠)
        // ===================================================================
        private void RemoveTeamFromTieBreaker(TeamSlot team)
        {
            if (turnLimitRanking.Contains(team)) return;
            bool waitingForLanding = tieBreakerPendingPlayers.Count == 0; // 전원 던지고 마지막 윷이 떨어지길 기다리는 중

            eliminatedTeams.Add(team);
            activeTeams.Remove(team);
            foreach (var group in pendingRankGroups) group.Remove(team);
            tieBreakerTeams.Remove(team);
            tieBreakerPendingPlayers.RemoveAll(p => MatchCompositionRule.GetPersonTeamSlot(settings, p) == team);
            QaDebugLog.Event("[타이브레이커] " + team + " 나감 → 남은 팀: " + string.Join(", ", tieBreakerTeams));

            if (waitingForLanding) return; // 착지하면 FinishTieBreakerRound가 남은 팀끼리 합산함
            if (tieBreakerTeams.Count <= 1) tieBreakerPendingPlayers.Clear(); // 겨룰 상대가 없으면 더 안 던짐
            if (tieBreakerPendingPlayers.Count == 0)
                StartCoroutine(FinishTieBreakerRoundAfterLanding());
            else if (turnManager.CurrentPerson != tieBreakerPendingPlayers[0])
                turnManager.BeginTieBreakerThrow(tieBreakerPendingPlayers[0]); // 던질 차례인 사람이 나갔으면 다음 사람으로
        }

        // 타이브레이커 마지막 윷이 착지할 때까지 기다림 (연출이 없거나 멈춰도 게임이 안 멈추게 최대 10초)
        private YutArena.Test.YutThrowManager yutThrowView;
        private const float TieBreakerLandingTimeoutSeconds = 10f;
        private System.Collections.IEnumerator FinishTieBreakerRoundAfterLanding()
        {
            if (yutThrowView == null) yutThrowView = FindFirstObjectByType<YutArena.Test.YutThrowManager>();
            float giveUpAt = Time.time + TieBreakerLandingTimeoutSeconds;
            while (yutThrowView != null && yutThrowView.IsThrowing && Time.time < giveUpAt)
                yield return null;
            FinishTieBreakerRound();
        }

        // 타이브레이커 한 라운드를 전원 다 던졌을 때: 팀별 합산 -> 순위 확정 or 재던지기
        private void FinishTieBreakerRound()
        {
            // 전원 다 던졌으니 팀별로 합산해서 비교
            var sumByTeam = new Dictionary<TeamSlot, int>();
            foreach (var team in tieBreakerTeams)
            {
                int sum = 0;
                for (int i = 1; i <= settings.playerCount && i <= 8; i++)
                {
                    var p = (PlayerSlot)i;
                    if (MatchCompositionRule.GetPersonTeamSlot(settings, p) != team) continue;
                    if (tieBreakerResults.TryGetValue(p, out var r))
                        sum += YutResultRule.GetMoveCount(r);
                }
                sumByTeam[team] = sum;
            }
            foreach (var kv in sumByTeam)
                QaDebugLog.Event("[타이브레이커] " + kv.Key + " 합산 결과: " + kv.Value);

            // 합이 큰 순서대로 다시 묶음을 나눠서, 지금 묶음 자리에 끼워 넣음
            // 예: A 5, B 5, C 2 -> [A,B] [C] -> A·B는 다시 타이브레이커, C는 그 다음 순위로 확정
            var splitGroups = tieBreakerTeams
                .GroupBy(t => sumByTeam[t])
                .OrderByDescending(g => g.Key)
                .Select(g => g.ToList())
                .ToList();
            if (splitGroups.Count == 1 && splitGroups[0].Count > 1)
                QaDebugLog.Event("[타이브레이커] 또 동점, 재던지기 라운드 시작");

            isTieBreakerActive = false;
            pendingRankGroups.RemoveAt(0);
            pendingRankGroups.InsertRange(0, splitGroups);
            ProcessNextRankGroup(); // 남은 묶음 계속 처리 (동점이면 다시 타이브레이커, 다 정해지면 게임 종료)
        }

        // ===================================================================
        // 이 팀의 "참먹이에 가장 가까운 말"까지 남은 칸수 = 팀의 대표 거리
        // 보드 위에 있는 말들만 보고, 말이 하나도 없으면 int.MaxValue로 남아서 자동으로 가장 불리해짐
        // ===================================================================
        private int GetClosestDistanceToGoal(TeamSlot team)
        {
            int minDistance = int.MaxValue;
            for (int i = 1; i <= MatchCompositionRule.GetCharacterCount(settings) && i <= 8; i++) // 말 주인 = 캐릭터
            {
                if (MatchCompositionRule.GetTeamSlot(settings, (PlayerSlot)i) != team) continue;
                if (!playerManager.TryGetPlayer(i, out var player)) continue;

                foreach (var piece in player.RuntimeData.Pieces)
                {
                    // 영서 함수: 보드 위에 있는 말만 성공(true), 나머지(대기중/완주/없음)는 false
                    if (pieceMovementManager.TryGetRemainingStepsToGoal(i, piece.PieceId, out int remainingSteps) &&
                        remainingSteps < minDistance)
                        minDistance = remainingSteps;
                }
            }
            return minDistance;
        }

        // 아직 게임에 남은 팀들을 플레이어 번호 순서대로 모음 (동점일 때 기본 순서가 매번 같게)
        private List<TeamSlot> GetActiveTeamsInPlayerOrder()
        {
            var teams = new List<TeamSlot>();
            for (int i = 1; i <= settings.playerCount && i <= 8; i++)
            {
                var team = MatchCompositionRule.GetPersonTeamSlot(settings, (PlayerSlot)i);
                if (activeTeams.Contains(team) && !teams.Contains(team))
                    teams.Add(team);
            }
            return teams;
        }
    }
}
