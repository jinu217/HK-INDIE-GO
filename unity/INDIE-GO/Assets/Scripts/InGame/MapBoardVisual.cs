using System;
using UnityEngine;
using YutArena.Common;

namespace YutArena.InGame
{
    /// <summary>Connects the individual tiles of a complete map prefab to the shared board.</summary>
    public sealed class MapBoardVisual : MonoBehaviour
    {
        [Serializable]
        private struct TileVisual
        {
            public BoardTileId tileId;
            [Tooltip("타일의 3D 오브젝트입니다. 원점은 말이 서는 윗면 중앙에 둡니다.")]
            public Transform visual;
        }

        [SerializeField] private TileVisual[] tiles = Array.Empty<TileVisual>();

        public Transform GetTileVisual(BoardTileId tileId)
        {
            foreach (TileVisual tile in tiles)
            {
                if (tile.tileId == tileId)
                    return tile.visual;
            }

            return null;
        }
    }
}
