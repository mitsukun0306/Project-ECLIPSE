using UnityEngine;

namespace Eclipse.Client
{
    /// <summary>Player preferences persisted with PlayerPrefs (works on every platform incl. WebGL).</summary>
    public sealed class Settings
    {
        public string PlayerName = "艦長";
        public string ServerUrl = DefaultServerUrl();
        public float Sensitivity = 1f;
        public bool InvertY;
        public float Volume = 0.8f;
        public int Quality = 1; // 0 low, 1 medium, 2 high

        public static string DefaultServerUrl()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            // Served by the game server itself: talk back to the same host.
            string page = Application.absoluteURL;
            if (!string.IsNullOrEmpty(page) && System.Uri.TryCreate(page, System.UriKind.Absolute, out var uri))
                return (uri.Scheme == "https" ? "wss://" : "ws://") + uri.Authority + "/ws";
#endif
            return "ws://localhost:8787/ws";
        }

        public static Settings Load()
        {
            var s = new Settings();
            s.PlayerName = PlayerPrefs.GetString("eclipse.name", s.PlayerName);
            s.ServerUrl = PlayerPrefs.GetString("eclipse.server", s.ServerUrl);
            s.Sensitivity = PlayerPrefs.GetFloat("eclipse.sens", s.Sensitivity);
            s.InvertY = PlayerPrefs.GetInt("eclipse.invert", 0) == 1;
            s.Volume = PlayerPrefs.GetFloat("eclipse.volume", s.Volume);
            s.Quality = PlayerPrefs.GetInt("eclipse.quality", Application.isMobilePlatform ? 0 : 1);
            return s;
        }

        public void Save()
        {
            PlayerPrefs.SetString("eclipse.name", PlayerName);
            PlayerPrefs.SetString("eclipse.server", ServerUrl);
            PlayerPrefs.SetFloat("eclipse.sens", Sensitivity);
            PlayerPrefs.SetInt("eclipse.invert", InvertY ? 1 : 0);
            PlayerPrefs.SetFloat("eclipse.volume", Volume);
            PlayerPrefs.SetInt("eclipse.quality", Quality);
            PlayerPrefs.Save();
        }

        public void Apply()
        {
            Application.targetFrameRate = Quality == 0 ? 30 : 60;
            QualitySettings.antiAliasing = Quality == 2 ? 4 : Quality == 1 ? 2 : 0;
            if (SoundBank.Instance != null) SoundBank.Instance.MasterVolume = Volume;
        }
    }
}
