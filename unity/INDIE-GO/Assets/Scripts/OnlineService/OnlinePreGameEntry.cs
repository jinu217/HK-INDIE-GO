using UnityEngine;
using UnityEngine.SceneManagement;

namespace YutArena.Online
{
    // The title scene owns its local menus. Attach only to its online entry at runtime.
    public static class OnlinePreGameEntry
    {
        // Optional application entry points can use the same view factory as the title button.
        internal static event System.Action<System.Func<OnlinePreGameView>> TitleReady;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded -= BindTitle;
            SceneManager.sceneLoaded += BindTitle;
        }

        private static void BindTitle(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != "StartScene") return;

            UnityEngine.UI.Button entry = null;
            GameObject oldPanel = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var button in root.GetComponentsInChildren<UnityEngine.UI.Button>(true))
                    if (button.name == "OnlinePlayBtn") entry = button;
                foreach (var child in root.GetComponentsInChildren<RectTransform>(true))
                    if (child.name == "OnlineGameButtons" || child.name == "OnlineGameBtns")
                        oldPanel = child.gameObject;
            }
            if (entry == null) return;

            // Returning from the shared waiting scene may already have a connected view.
            OnlinePreGameView panel = Object.FindFirstObjectByType<OnlinePreGameView>();
            OnlinePreGameView GetPanel()
            {
                if (panel == null)
                {
                    var prefab = Resources.Load<GameObject>("OnlinePreGame");
                    if (prefab == null) { Debug.LogError("OnlinePreGame 프리팹을 찾을 수 없습니다."); return null; }
                    panel = Object.Instantiate(prefab).GetComponent<OnlinePreGameView>();
                    SceneManager.MoveGameObjectToScene(panel.gameObject, scene);
                }
                if (oldPanel != null) oldPanel.SetActive(false);
                return panel;
            }

            entry.onClick.AddListener(() => GetPanel()?.Open());
            if (panel == null) TitleReady?.Invoke(GetPanel);
        }
    }
}
