using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace YutArena.Online
{
    /// <summary>Online-only room information authored in LobbyScene.</summary>
    public sealed class OnlineLobbyDetails : MonoBehaviour
    {
        [SerializeField] private TMP_Text roomName, roomCode, message;
        [SerializeField] private Button copy, invite;
        private OnlinePreGameView room;

        internal void Bind(OnlinePreGameView view)
        {
            room = view;
            copy.onClick.AddListener(Copy);
            invite.onClick.AddListener(Invite);
            SetMessage(string.Empty);
            gameObject.SetActive(true);
        }

        internal void Render(OnlineLobbySnapshot snapshot)
        {
            roomName.text = snapshot.roomName;
            roomCode.text = snapshot.sessionId;
        }

        internal void SetMessage(string value) => message.text = value;

        private void Copy() => room?.CopyCode(false);
        private void Invite() => room?.CopyCode(true);

        private void OnDestroy()
        {
            copy.onClick.RemoveListener(Copy);
            invite.onClick.RemoveListener(Invite);
        }
    }
}
