using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace YutArena.Online
{
    public sealed class OnlinePreGameRow : MonoBehaviour, IPointerClickHandler
    {
        [SerializeField] private UnityEngine.UI.Image background;
        [SerializeField] private UnityEngine.UI.Button select;
        [SerializeField] private Sprite normal, selected;
        [SerializeField] private TMP_Text nameLabel, modeLabel, mapLabel, countLabel, stateLabel;
        [SerializeField] private GameObject lockIcon;
        public OnlineRoomInfo Room { get; private set; }
        private Action<OnlineRoomInfo> join;

        public void Bind(OnlineRoomInfo room, Action<string> selectRoom, Action<OnlineRoomInfo> joinRoom)
        {
            Room = room;
            join = joinRoom;
            select.onClick.AddListener(() => selectRoom(room.SessionId));
            nameLabel.text = room.RoomName;
            modeLabel.text = OnlineLobbyLabels.Mode(room.GameMode);
            mapLabel.text = room.MapType.HasValue ? OnlineLobbyLabels.Map(room.MapType.Value) : "—";
            countLabel.text = $"{room.PlayerCount}/{room.Capacity}";
            stateLabel.text = room.IsOpen ? room.CanJoin ? "대기 중" : "가득 참" : "참가 불가";
            lockIcon.SetActive(room.RequiresPassword);
        }

        public void SetSelected(bool value) => background.sprite = value ? selected : normal;

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left && eventData.clickCount == 2 && Room != null)
                join?.Invoke(Room);
        }
    }
}
