using Eclipse.Core;
using UnityEngine;

namespace Eclipse.Client
{
    public enum AppScreen { Title, Offline, Online, Lobby, Settings, Help, Playing }

    /// <summary>
    /// Composition root. Owns the scene objects (sea, camera, effects, audio, world view) and
    /// switches between menus, offline matches and online matches.
    /// </summary>
    public sealed partial class GameApp : MonoBehaviour
    {
        public static GameApp Instance { get; private set; }

        private Settings _settings;
        private SeaEnvironment _sea;
        private CameraRig _rig;
        private WorldView _view;
        private readonly Hud _hud = new Hud();
        private readonly PlayerControls _controls = new PlayerControls();

        private AppScreen _screen = AppScreen.Title;
        private AppScreen _returnScreen = AppScreen.Title;
        private LocalSession _attract;
        private IGameSession _session;   // the match being played (local or network)
        private NetSession _net;         // live connection (lobby + match)
        private bool _menuOpen;
        private bool _cursorLocked;
        private int _ownUnitId;
        private int _lastOwnProjectile;
        private float _endedAt = -1f;

        // Offline setup choices.
        private Team _pickTeam = Team.Blue;
        private Role _pickRole = Role.Fleet;
        private AiSkill _pickSkill = AiSkill.Normal;
        private string _joinCode = "";

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            Screen.sleepTimeout = SleepTimeout.NeverSleep;

            _settings = Settings.Load();
            foreach (var c in FindObjectsByType<Camera>(FindObjectsSortMode.None)) c.gameObject.SetActive(false); // scene placeholder cameras
            _sea = SeaEnvironment.Create();
            _rig = CameraRig.Create();
            Effects.Create();
            SoundBank.Create();
            _view = WorldView.Create();
            _view.OnEvent = (e, s) => _hud.OnEvent(e, s, _view);
            _settings.Apply();
            _controls.Sensitivity = _settings.Sensitivity;
            _controls.InvertY = _settings.InvertY;
            StartAttract();
        }

        // ------------------------------------------------------------------ sessions

        private void StartAttract()
        {
            _attract?.Dispose();
            _attract = new LocalSession(Team.Blue, Role.Fleet, AiSkill.Normal, "", (uint)Random.Range(1, int.MaxValue), true);
            _attract.Match.World.TimeLimit = 600f;
            _view.Clear();
            _attract.SnapshotReceived += s => { if (_session == null) _view.OnSnapshot(s, _rig.transform.position); };
            _rig.Mode = CameraMode.Attract;
        }

        private void StartOffline()
        {
            EndMatch(false);
            _attract?.Dispose();
            _attract = null;
            var local = new LocalSession(_pickTeam, _pickRole, _pickSkill, _settings.PlayerName, (uint)Random.Range(1, int.MaxValue));
            BeginMatch(local);
        }

        private void BeginMatch(IGameSession session)
        {
            _session = session;
            _view.Clear();
            _hud.Reset();
            _ownUnitId = 0;
            _lastOwnProjectile = 0;
            _endedAt = -1f;
            _menuOpen = false;
            _rig.Mode = CameraMode.Chase;
            _rig.Zoom = 1f;
            _session.SnapshotReceived += OnSnapshot;
            _screen = AppScreen.Playing;
            if (session.Buffer.Latest != null) OnSnapshot(session.Buffer.Latest);
        }

        private void EndMatch(bool toMenu)
        {
            if (_session != null)
            {
                _session.SnapshotReceived -= OnSnapshot;
                if (_session is LocalSession) _session.Dispose();
                _session = null;
            }
            SetCursorLock(false);
            SoundBank.Instance?.SetEngine(null, 0);
            if (toMenu)
            {
                _screen = _net != null && _net.Phase != NetPhase.Disconnected ? AppScreen.Lobby : AppScreen.Title;
                if (_attract == null) StartAttract();
            }
        }

        private void OnSnapshot(Snapshot s)
        {
            _view.OnSnapshot(s, _rig.transform.position);
            int own = s.Own?.UnitId ?? 0;
            if (own != _ownUnitId)
            {
                _ownUnitId = own;
                if (own != 0 && s.TryGetUnit(own, out var u))
                {
                    _controls.ResetFor(u.Kind, u.Throttle, u.Kind == UnitKind.Submarine ? u.OrderedDepth : 0f);
                    _rig.ResetBehind(u.Heading);
                    if (_rig.Mode == CameraMode.Spectate || _rig.Mode == CameraMode.Weapon) _rig.Mode = CameraMode.Chase;
                    _hud.Banner($"{u.Name} 指揮中", Ui.Friendly, 2.5f);
                }
                else _controls.Kind = null;
            }
            foreach (var e in s.Events)
            {
                if (e.Kind == EventKind.Launch && e.A == own && own != 0)
                {
                    var k = (WeaponKind)e.Sub;
                    if (k != WeaponKind.NavalGun && k != WeaponKind.SurfaceToAir) _lastOwnProjectile = e.B;
                }
            }
            if (s.Phase == MatchPhase.Ended && _endedAt < 0) { _endedAt = Time.time; SetCursorLock(false); }
        }

        // ------------------------------------------------------------------ frame loop

        private void Update()
        {
            float dt = Time.deltaTime;
            _attract?.Update(dt);
            if (_net != null && _net != _session) _net.Update(dt);

            if (_net != null)
            {
                if (_net.Phase == NetPhase.Disconnected && (_screen == AppScreen.Lobby || _session == _net))
                {
                    if (_session == _net) EndMatch(false);
                    _screen = AppScreen.Online;
                }
                else if (_net.Phase == NetPhase.InMatch && _session != _net)
                {
                    _attract?.Dispose();
                    _attract = null;
                    BeginMatch(_net);
                }
                else if (_session == _net && _net.Phase == NetPhase.InRoom)
                {
                    // Server moved the room back to the lobby after the match.
                    EndMatch(true);
                }
            }

            if (_session == null) return;
            if (_session is LocalSession ls) ls.Paused = _menuOpen;
            _session.Update(dt);

            bool ended = _view.Latest != null && _view.Latest.Phase == MatchPhase.Ended;
            bool playing = !_menuOpen && !ended;
            HandleCursor(playing);
            var input = _controls.Update(_rig, _view.Latest, _cursorLocked, playing, dt);
            if (_controls.MenuRequested && !ended) { _menuOpen = !_menuOpen; SetCursorLock(false); }
            if (playing)
            {
                if (InputAdapter.KeyDown(KeyId.C))
                {
                    if (_rig.Mode == CameraMode.Weapon) _rig.Mode = CameraMode.Chase;
                    else if (_view.Projectiles.ContainsKey(_lastOwnProjectile)) _rig.FollowWeapon(_lastOwnProjectile);
                    else _hud.Banner("追従できる自分の兵装がありません", Ui.Dim, 1.5f);
                }
                if (InputAdapter.KeyDown(KeyId.Tab)) CycleSpectate();
            }
            _session.SendInput(input);

            var own = _view.OwnUnit;
            if (own != null && own.Alive) SoundBank.Instance?.SetEngine(own.Kind, Mathf.Abs(own.State.Throttle));
            else SoundBank.Instance?.SetEngine(null, 0);
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            IGameSession render = _session ?? (IGameSession)_attract;
            _view.Render(render, dt, _rig.transform.position);
            var own = _session != null ? _view.OwnUnit : null;
            if (own != null) own.TurretAim = _rig.AimPoint;
            if (_session != null && (own == null || !own.Alive) && _rig.Mode != CameraMode.Weapon) _rig.Mode = CameraMode.Spectate;
            _rig.Tick(_view, own != null && own.Alive ? own : null, dt);
            _sea.Follow(_rig.Cam, dt);
        }

        private void CycleSpectate()
        {
            var s = _view.Latest;
            if (s == null) return;
            bool next = false;
            int first = 0;
            foreach (var u in _view.Units.Values)
            {
                if (!u.Alive || u.Team != s.ViewerTeam) continue;
                if (first == 0) first = u.Id;
                if (next) { _rig.SpectateUnitId = u.Id; return; }
                if (u.Id == _rig.SpectateUnitId) next = true;
            }
            _rig.SpectateUnitId = first;
        }

        private void HandleCursor(bool playing)
        {
            bool wantMouseLook = playing && !InputAdapter.TouchMode && _rig.Mode != CameraMode.Tactical;
            if (!wantMouseLook) { if (_cursorLocked) SetCursorLock(false); return; }
            if (!_cursorLocked && InputAdapter.MouseButtonDown(0) && GUIUtility.hotControl == 0) SetCursorLock(true);
#if UNITY_WEBGL && !UNITY_EDITOR
            // The browser can drop pointer lock on its own (Esc, focus loss).
            if (_cursorLocked && Cursor.lockState != CursorLockMode.Locked) { _cursorLocked = false; _menuOpen = true; }
#endif
        }

        private void SetCursorLock(bool locked)
        {
            _cursorLocked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        private void OnApplicationFocus(bool focus)
        {
            if (!focus && _cursorLocked) { SetCursorLock(false); if (_session != null) _menuOpen = true; }
        }

        private void OnDestroy()
        {
            _attract?.Dispose();
            _net?.Dispose();
        }
    }
}
