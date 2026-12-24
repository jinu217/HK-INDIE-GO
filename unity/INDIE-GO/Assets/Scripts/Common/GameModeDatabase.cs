using System;
using System.Collections.Generic;
using UnityEngine;

namespace YutArena.Common
{
    [Serializable]
    public class GameModeEntry
    {
        [Min(0)] public int index;
        public Sprite image;
        public string modeName;
        [TextArea(3, 8)] public string description;
        [Tooltip("게임 시작 설정에 전달할 모드")]
        public GameMode gameMode;
    }

    [CreateAssetMenu(fileName = "GameModeDatabase", menuName = "Game Mode/Game Mode Database")]
    public class GameModeDatabase : ScriptableObject
    {
        public static string DisplayName(GameMode mode, string fallback = null) => mode switch
        {
            GameMode.Classic => "클래식",
            GameMode.Escape => "이스케이프",
            GameMode.KillTheKing => "킬 더 킹",
            _ => string.IsNullOrWhiteSpace(fallback) ? mode.ToString() : fallback
        };

        [SerializeField] private List<GameModeEntry> modes = new List<GameModeEntry>
        {
            new GameModeEntry { index = 0, modeName = "Classic", gameMode = GameMode.Classic },
            new GameModeEntry { index = 1, modeName = "Escape", gameMode = GameMode.Escape },
            new GameModeEntry { index = 2, modeName = "Kill The King", gameMode = GameMode.KillTheKing }
        };

        public GameModeEntry FindByMode(GameMode mode)
        {
            return modes?.Find(entry => entry != null && entry.gameMode == mode);
        }
    }
}
