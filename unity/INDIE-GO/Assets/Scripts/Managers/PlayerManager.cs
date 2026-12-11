using System;
using System.Collections.Generic;
using UnityEngine;
using YutArena.Common;
using YutArena.InGame;

/// <summary>
/// 미리 배치된 PlayerSlot들을 활성화하고, 현재 게임에 참가 중인 플레이어를 관리한다.
/// playerSlots 배열에는 PlayerSlot_1부터 순서대로 PlayerController를 등록해야 한다.
/// </summary>
public sealed class PlayerManager : MonoBehaviour
{
    [Header("Scene Slots")]
    [SerializeField] private PlayerController[] playerSlots;

    [Header("Classic Mode")]
    [Min(1)]
    [SerializeField] private int piecesPerPlayer = 4;

    private readonly List<PlayerController> activePlayers = new List<PlayerController>();

    public IReadOnlyList<PlayerController> ActivePlayers => activePlayers;
    public int MaxPlayerCount => playerSlots == null ? 0 : playerSlots.Length;

    /// <summary>
    /// 캐릭터 선택 완료 후 호출한다. playerNames를 주지 않으면 "Player 1" 등의 기본 이름을 사용한다.
    /// </summary>
    public void SetupPlayers(int playerCount, IReadOnlyList<string> playerNames = null)
    {
        SetupPlayers(playerCount, piecesPerPlayer, playerNames);
    }

    /// <summary>
    /// Creates the active player slots from the settings delivered by the lobby.
    /// </summary>
    public void SetupPlayers(GameStartSettings settings, IReadOnlyList<string> playerNames = null)
    {
        if (settings == null)
            throw new ArgumentNullException(nameof(settings));

        // 2인 1조: 팀 캐릭터(1번=빨강, 2번=파랑)가 팀원 두 명 몫의 말을 함께 쓴다.
        // 시작 말 개수 4 → 팀마다 8개. 사람 3·4번 슬롯은 조작되지 않는 자리라 기존 개수 그대로 둔다.
        bool sharedTeam = MatchCompositionRule.UsesSharedTeamCharacter(settings);
        SetupPlayers(settings.playerCount, settings.pieceCountPerPlayer, playerNames,
            sharedTeam ? MatchCompositionRule.GetCharacterCount(settings) : 0,
            settings.pieceCountPerPlayer * 2, settings);
    }

    private void SetupPlayers(int playerCount, int pieceCountPerPlayer, IReadOnlyList<string> playerNames,
        int sharedCharacterCount = 0, int sharedCharacterPieceCount = 0, GameStartSettings settings = null)
    {
        ValidateSetupRequest(playerCount, pieceCountPerPlayer, playerNames);
        activePlayers.Clear();

        for (int slotIndex = 0; slotIndex < playerSlots.Length; slotIndex++)
        {
            PlayerController slot = playerSlots[slotIndex];
            slot.ResetPlayer();
            slot.gameObject.SetActive(false);
        }

        for (int playerIndex = 0; playerIndex < playerCount; playerIndex++)
        {
            int playerId = playerIndex + 1;
            string playerName = playerNames == null ? null : playerNames[playerIndex];
            PlayerController player = playerSlots[playerIndex];

            player.gameObject.SetActive(true);
            int pieceCount = playerIndex < sharedCharacterCount ? sharedCharacterPieceCount : pieceCountPerPlayer;
            player.Initialize(playerId, playerName, pieceCount);
            // 2인 1조는 팀 캐릭터가 그 팀 대표(번호가 가장 작은 팀원)의 선택을 쓴다. 그 외에는 자기 선택.
            int selectionIndex = settings != null
                ? (int)MatchCompositionRule.GetCharacterSelectionPerson(settings, (PlayerSlot)playerId) - 1
                : playerIndex;
            ApplySelectedCharacter(player, selectionIndex);
            activePlayers.Add(player);
        }
    }

    private static void ApplySelectedCharacter(PlayerController player, int playerIndex)
    {
        if (!CharacterSelectionResult.TryGetCharacterData(playerIndex, out CharacterData characterData))
        {
            Debug.LogWarning($"Player {playerIndex + 1}: 챔피언 선택 정보가 없어 Inspector의 Job Piece Prefab을 사용합니다.", player);
            return;
        }

        if (characterData.piecePrefab == null)
        {
            Debug.LogError($"Player {playerIndex + 1}: {characterData.name}에 Piece Prefab이 지정되지 않았습니다.", player);
            return;
        }

        player.SetSelectedCharacter(characterData);

        if (player.JobPiecePrefab != characterData.piecePrefab)
        {
            Debug.LogError($"Player {playerIndex + 1}: 선택된 말 프리팹을 PlayerSlot에 반영하지 못했습니다.", player);
            return;
        }

    }

    public bool TryGetPlayer(int playerId, out PlayerController player)
    {
        int index = playerId - 1;
        if (index >= 0 && index < activePlayers.Count)
        {
            player = activePlayers[index];
            return true;
        }

        player = null;
        return false;
    }

    //수정: 스킬/아이템 등의 공통 CC 적용 API. 상태는 기존 말 데이터에 직접 저장됩니다.
    public bool TryApplyPieceCc(int playerId, int pieceId, CcDefine type,
        int remainingOwnerTurns = 0, int value = 1, int sourcePlayerId = -1, int sourcePieceId = -1)
    {
        return TryGetPlayer(playerId, out var player) &&
            player.TryGetPieceData(pieceId, out var piece) &&
            CcEffectService.Apply(piece, type, remainingOwnerTurns, value, sourcePlayerId, sourcePieceId);
    }

    public bool TryGetPieceCc(int playerId, int pieceId, out PieceCcCollection cc)
    {
        cc = null;
        if (!TryGetPlayer(playerId, out var player) || !player.TryGetPieceData(pieceId, out var piece))
            return false;
        cc = piece.Cc;
        return true;
    }

    private void ValidateSetupRequest(int playerCount, int pieceCountPerPlayer, IReadOnlyList<string> playerNames)
    {
        if (playerSlots == null || playerSlots.Length == 0)
            throw new InvalidOperationException("PlayerManager에 PlayerSlot이 등록되지 않았습니다.");
        if (pieceCountPerPlayer <= 0)
            throw new InvalidOperationException("말 수는 1 이상이어야 합니다.");
        if (playerCount < 1 || playerCount > playerSlots.Length)
            throw new ArgumentOutOfRangeException(nameof(playerCount),
                $"플레이어 수는 1명부터 {playerSlots.Length}명까지 가능합니다.");
        if (playerNames != null && playerNames.Count != playerCount)
            throw new ArgumentException("playerNames의 개수는 playerCount와 같아야 합니다.", nameof(playerNames));

        for (int i = 0; i < playerSlots.Length; i++)
        {
            if (playerSlots[i] == null)
                throw new InvalidOperationException($"playerSlots[{i}]가 비어 있습니다.");
        }
    }
}
