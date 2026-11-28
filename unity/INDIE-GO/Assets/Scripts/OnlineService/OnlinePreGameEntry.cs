using UnityEngine;
using UnityEngine.SceneManagement;

namespace YutArena.Online
{
    // The title scene owns its local menus. Attach only to its online entry at runtime.
    public static class OnlinePreGameEntry
    {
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

            OnlinePreGameView panel = null;
            entry.onClick.AddListener(() =>
            {
                if (panel == null)
                {
                    var prefab = Resources.Load<GameObject>("OnlinePreGame");
                    if (prefab == null) { Debug.LogError("OnlinePreGame 프리팹을 찾을 수 없습니다."); return; }
                    panel = Object.Instantiate(prefab).GetComponent<OnlinePreGameView>();
                    SceneManager.MoveGameObjectToScene(panel.gameObject, scene);
                }
                if (oldPanel != null) oldPanel.SetActive(false);
                panel.Open();
            });
        }
    }
}
