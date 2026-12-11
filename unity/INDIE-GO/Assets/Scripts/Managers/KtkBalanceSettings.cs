using UnityEngine;

namespace YutArena.Managers
{
    // ===================================================================
    // 킬 더 킹 칼·방패 생성 라운드 밸런스 칸 (기획 4-2, 6, 12)
    // Project 창에서 Assets/Scripts/Resources/KtkBalance 를 클릭 -> 인스펙터에서 숫자만 바꾸면 됨.
    // - 플레이 중에 바꿔도 다음 라운드 시작부터 바로 적용, 플레이를 꺼도 값은 남음
    // - 빌드에도 이 값이 그대로 들어감
    // - 에셋이 없으면 KillTheKingManager 안의 기획서 기본값을 씀 (자동 테스트도 기본값)
    // ===================================================================
    [CreateAssetMenu(fileName = "KtkBalance", menuName = "YutArena/킬 더 킹 밸런스")]
    public class KtkBalanceSettings : ScriptableObject
    {
        public const string ResourcePath = "KtkBalance"; // Resources.Load 경로 (Resources/KtkBalance.asset)

        [Header("아이템 첫 생성 (기획: 1라운드엔 없고 2라운드부터)")]
        [Tooltip("이 라운드가 시작될 때 칼·방패가 처음 생성됨")]
        [Min(1)] public int firstItemRound = 2;

        [Header("먹힌 뒤 다시 생성: 먹힌 라운드를 빼고 N라운드를 비운 뒤 다음 라운드에 생성")]
        [Tooltip("기획 2: 3라운드에 먹힘 -> 6라운드에 생성")]
        [Min(0)] public int swordEmptyRounds = 2;

        [Tooltip("기획 4: 3라운드에 먹힘 -> 8라운드에 생성")]
        [Min(0)] public int shieldEmptyRounds = 4;

        [Tooltip("서든데스 중 칼. 기획 1: 3라운드에 먹힘 -> 5라운드에 생성")]
        [Min(0)] public int suddenDeathSwordEmptyRounds = 1;
    }
}
