using UnityEngine;

namespace Eclipse.Client
{
    /// <summary>
    /// Starts the game in any scene (even an empty one): the whole world is built from code,
    /// so the project needs no prefabs or hand-made scenes to run.
    /// </summary>
    public static class Bootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Start()
        {
            if (GameApp.Instance != null) return;
            new GameObject("ECLIPSE").AddComponent<GameApp>();
        }
    }
}
