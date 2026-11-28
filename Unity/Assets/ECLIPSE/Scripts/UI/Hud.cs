using System.Collections.Generic;
using Eclipse.Core;
using UnityEngine;

namespace Eclipse.Client
{
    /// <summary>In-battle heads-up display (IMGUI). Reads only snapshot/view data.</summary>
    public sealed class Hud
    {
        private struct FeedLine { public string Text; public Color Color; public float Until; }
        private readonly List<FeedLine> _feed = new List<FeedLine>();
        private string _banner;
        private Color _bannerColor;
        private float _bannerUntil;
        private string _hitText;
        private float _hitUntil;
        private float _torpedoWarnUntil, _missileWarnUntil;
        private Vector3 _threatPos;
        private int _lastLock;
        public float RadarRange = 15000f;

        public void Reset()
        {
            _feed.Clear();
            _banner = null;
            _hitText = null;
            _torpedoWarnUntil = _missileWarnUntil = 0;
            _lastLock = 0;
        }

        private static string Verb(UnitKind k) => k == UnitKind.Fighter ? "撃墜" : "撃沈";

        public void OnEvent(GameEvent e, Snapshot s, WorldView world)
        {
            int own = s.Own?.UnitId ?? 0;
            float now = Time.time;
            switch (e.Kind)
            {
                case EventKind.Destroyed:
                {
                    var victim = world.GetUnit(e.B);
                    var killer = world.GetUnit(e.A);
                    string vName = victim != null ? victim.Name : "敵ユニット";
                    UnitKind vKind = victim != null ? victim.Kind : UnitKind.Frigate;
                    string kName = killer != null ? killer.Name : "不明";
                    bool friendlyVictim = victim != null && victim.Team == s.ViewerTeam;
                    Color c = friendlyVictim ? Ui.Bad : Ui.Good;
                    _feed.Add(new FeedLine { Text = $"{kName} が {vName} を{Verb(vKind)}", Color = c, Until = now + 8f });
                    if (e.A == own && own != 0) Banner($"{vName} {Verb(vKind)}！", Ui.Good, 3f);
                    if (e.B == own && own != 0) Banner(vKind == UnitKind.Fighter ? "被撃墜" : "被撃沈", Ui.Bad, 4f);
                    break;
                }
                case EventKind.Hit:
                    if (e.A == own && own != 0)
                    {
                        _hitText = $"命中  -{e.Value:0}";
                        _hitUntil = now + 1.2f;
                        SoundBank.Instance?.PlayUi(Sfx.Hit, 0.5f);
                    }
                    if (e.B == own && own != 0)
                    {
                        _threatPos = new Vector3(e.Pos.x, e.Pos.y, e.Pos.z);
                        Banner($"被弾  -{e.Value:0}", Ui.Warn, 1.2f);
                    }
                    break;
                case EventKind.TorpedoWarning:
                    if (e.B == own && own != 0)
                    {
                        _torpedoWarnUntil = now + 8f;
                        _threatPos = new Vector3(e.Pos.x, e.Pos.y, e.Pos.z);
                        SoundBank.Instance?.PlayUi(Sfx.Warning, 0.8f);
                    }
                    break;
                case EventKind.MissileWarning:
                    if (e.B == own && own != 0)
                    {
                        _missileWarnUntil = now + 5f;
                        _threatPos = new Vector3(e.Pos.x, e.Pos.y, e.Pos.z);
                        SoundBank.Instance?.PlayUi(Sfx.Warning, 0.7f);
                    }
                    break;
                case EventKind.Intercept:
                {
                    var shooter = world.GetUnit(e.A);
                    if (shooter != null && shooter.Id == own) Banner("ミサイル迎撃", Ui.Good, 1.5f);
                    break;
                }
            }
            if (_feed.Count > 6) _feed.RemoveAt(0);
        }

        public void Banner(string text, Color c, float seconds)
        {
            _banner = text;
            _bannerColor = c;
            _bannerUntil = Time.time + seconds;
        }

        // ================================================================== drawing

        public void Draw(WorldView world, CameraRig cam, PlayerControls controls, IGameSession session)
        {
            var s = world.Latest;
            if (s == null) return;
            var own = world.OwnUnit;
            float W = Screen.width, H = Screen.height;
            bool touch = InputAdapter.TouchMode;

            if (cam.PeriscopeView) DrawPeriscope(cam, own);
            if (cam.SonarView)
            {
                Ui.Fill(new Rect(0, 0, W, H), new Color(0f, 0.03f, 0.05f, 0.45f));
                Ui.Text(new Rect(0, H * 0.35f, W, Ui.U(30)), "ソナー表示 ― 潜望鏡深度 (18m) まで浮上すると目視できます", 18, TextAnchor.MiddleCenter, Ui.Dim);
            }

            DrawMarkers(world, cam, s);
            if (own != null && own.Alive)
            {
                DrawCrosshair(cam, own, s);
                DrawStatus(own, controls, s);
                DrawWeapons(own, s, controls, touch);
            }
            else if (s.Phase == MatchPhase.Running)
            {
                bool any = false;
                foreach (var u in world.Units.Values) if (u.Alive && u.Team == s.ViewerTeam) { any = true; break; }
                string msg = any ? "乗艦を失いました ― 次の味方ユニットへ移乗を試みています（Tab：観戦対象の切替）" : "味方戦力は全滅しました";
                Ui.Text(new Rect(0, H * 0.18f, W, Ui.U(30)), msg, 18, TextAnchor.MiddleCenter, Ui.Warn, true);
            }
            DrawCompass(cam, own);
            DrawRadar(world, cam, s, own);
            DrawMatchInfo(world, s, session);
            DrawFeed();
            DrawWarnings(cam, own);
            DrawBanner();
            if (touch) DrawTouch(controls);
            if (controls.ShowHelp) DrawHelp(controls.Kind);
            else if (!touch) Ui.Text(new Rect(W - Ui.U(330), H - Ui.U(24), Ui.U(320), Ui.U(20)), "H：操作説明   V：視点   Esc：メニュー", 12, TextAnchor.LowerRight, Ui.Dim);
            Ui.Text(new Rect(W * 0.5f - Ui.U(200), Ui.U(52), Ui.U(400), Ui.U(20)), CameraRig.ModeName(cam.Mode, own?.Kind), 13, TextAnchor.MiddleCenter, Ui.Dim);
        }

        private static float Kt(float ms) => ms * 1.94384f;

        private void DrawStatus(UnitView own, PlayerControls controls, Snapshot s)
        {
            var st = own.State;
            var spec = Specs.Of(own.Kind);
            float x = Ui.U(16), w = Ui.U(300);
            float h = Ui.U(own.Kind == UnitKind.Fighter ? 150 : own.Kind == UnitKind.Submarine ? 200 : 170);
            float y = Screen.height - h - Ui.U(16);
            if (InputAdapter.TouchMode) y = Ui.U(250); // keep the thumb area free
            var r = new Rect(x, y, w, h);
            Ui.PanelBox(r);
            float lx = x + Ui.U(12), ly = y + Ui.U(8);
            Ui.Text(new Rect(lx, ly, w, Ui.U(22)), $"<b>{st.Name}</b>  <color=#9fb8c4>{spec.DisplayName}</color>", 17);
            ly += Ui.U(26);
            Color hpCol = st.Hp > 0.6f ? Ui.Good : st.Hp > 0.3f ? Ui.Warn : Ui.Bad;
            Ui.Text(new Rect(lx, ly, Ui.U(60), Ui.U(18)), "耐久", 13, TextAnchor.UpperLeft, Ui.Dim);
            Ui.Bar(new Rect(lx + Ui.U(44), ly + Ui.U(4), w - Ui.U(110), Ui.U(10)), st.Hp, hpCol);
            Ui.Text(new Rect(x + w - Ui.U(60), ly, Ui.U(48), Ui.U(18)), $"{st.Hp * 100f:0}%", 13, TextAnchor.UpperRight, hpCol);
            ly += Ui.U(22);

            if (own.Kind == UnitKind.Fighter)
            {
                Ui.Text(new Rect(lx, ly, w, Ui.U(20)), $"速度 <b>{st.Speed * 3.6f:0}</b> km/h    高度 <b>{st.Pos.y:0}</b> m", 16);
                ly += Ui.U(24);
                Ui.Text(new Rect(lx, ly, Ui.U(60), Ui.U(18)), "推力", 13, TextAnchor.UpperLeft, Ui.Dim);
                Ui.Bar(new Rect(lx + Ui.U(44), ly + Ui.U(4), w - Ui.U(110), Ui.U(10)), controls.ThrottleOrder, Ui.Friendly);
                Ui.Text(new Rect(x + w - Ui.U(60), ly, Ui.U(48), Ui.U(18)), $"{controls.ThrottleOrder * 100f:0}%", 13, TextAnchor.UpperRight);
                ly += Ui.U(22);
                Ui.Text(new Rect(lx, ly, w, Ui.U(20)), $"フレア  {s.Own?.Flares ?? 0}" + ((s.Own?.FlareCooldown ?? 0) > 0 ? "  (装填中)" : ""), 14, TextAnchor.UpperLeft, Ui.Dim);
                if (st.Speed < spec.MinSpeed * 1.05f) Ui.Text(new Rect(lx + Ui.U(150), ly, w, Ui.U(20)), "失速注意", 14, TextAnchor.UpperLeft, Ui.Warn, true);
                if (st.Pos.y < 150f) Ui.Text(new Rect(lx + Ui.U(150), ly - Ui.U(46), w, Ui.U(20)), "低高度", 14, TextAnchor.UpperLeft, Ui.Warn, true);
                return;
            }

            Ui.Text(new Rect(lx, ly, w, Ui.U(20)), $"速力 <b>{Kt(Mathf.Abs(st.Speed)):0.0}</b> ノット{(st.Speed < -0.2f ? " (後進)" : "")}", 16);
            ly += Ui.U(24);
            // Engine order telegraph.
            int order = Telegraph.Nearest(controls.ThrottleOrder);
            float cw = (w - Ui.U(24)) / Telegraph.Stops.Length;
            for (int i = 0; i < Telegraph.Stops.Length; i++)
            {
                var cr = new Rect(lx + i * cw, ly, cw - Ui.U(2), Ui.U(18));
                bool on = i == order;
                Ui.Fill(cr, on ? new Color(0.25f, 0.6f, 0.8f, 0.9f) : new Color(1, 1, 1, 0.07f));
                Ui.Text(cr, Telegraph.Names[i].Replace("後進", "後"), 10, TextAnchor.MiddleCenter, on ? Color.white : Ui.Dim, on, false);
            }
            ly += Ui.U(24);
            // Rudder angle indicator.
            Ui.Text(new Rect(lx, ly, Ui.U(40), Ui.U(18)), "舵", 13, TextAnchor.UpperLeft, Ui.Dim);
            var rr = new Rect(lx + Ui.U(30), ly + Ui.U(6), w - Ui.U(54), Ui.U(6));
            Ui.Fill(rr, new Color(1, 1, 1, 0.1f));
            Ui.Fill(new Rect(rr.center.x - Ui.U(1), rr.y - Ui.U(3), Ui.U(2), rr.height + Ui.U(6)), Ui.Dim);
            float rx = rr.center.x + st.Rudder * rr.width * 0.5f;
            Ui.Fill(new Rect(rx - Ui.U(4), rr.y - Ui.U(4), Ui.U(8), rr.height + Ui.U(8)), Ui.Warn);
            ly += Ui.U(22);
            Ui.Text(new Rect(lx, ly, w, Ui.U(18)), $"針路 {MathX.CompassDeg(st.Heading):000}°", 14, TextAnchor.UpperLeft, Ui.Dim);

            if (own.Kind == UnitKind.Submarine)
            {
                ly += Ui.U(22);
                float depth = -st.Pos.y;
                Ui.Text(new Rect(lx, ly, w, Ui.U(20)), $"深度 <b>{depth:0}</b> m  →  指令 {DepthOrders.Names[DepthOrders.Nearest(controls.DepthOrder)]}", 15);
                ly += Ui.U(22);
                float noise = World.NoiseLevel(new Unit(0, UnitKind.Submarine, st.Team, "") { Speed = st.Speed, Pos = st.Pos });
                Ui.Text(new Rect(lx, ly, Ui.U(70), Ui.U(18)), "放射雑音", 13, TextAnchor.UpperLeft, Ui.Dim);
                Ui.Bar(new Rect(lx + Ui.U(70), ly + Ui.U(4), w - Ui.U(140), Ui.U(10)), noise / 1.6f, noise > 0.8f ? Ui.Warn : Ui.Good);
                if (st.Detected) Ui.Text(new Rect(x + w - Ui.U(64), ly - Ui.U(2), Ui.U(56), Ui.U(20)), "被探知", 14, TextAnchor.UpperRight, Ui.Bad, true);
            }
        }

        private void DrawWeapons(UnitView own, Snapshot s, PlayerControls controls, bool touch)
        {
            if (s.Own == null) return;
            var spec = Specs.Of(own.Kind);
            int n = s.Own.Weapons.Length;
            float w = Ui.U(270), rowH = Ui.U(26);
            float h = rowH * n + Ui.U(16);
            float x = Screen.width - w - Ui.U(16);
            float y = touch ? Ui.U(250) : Screen.height - h - Ui.U(40);
            Ui.PanelBox(new Rect(x, y, w, h));
            for (int i = 0; i < n; i++)
            {
                var ws = s.Own.Weapons[i];
                var wspec = spec.Weapons[i];
                var rr = new Rect(x + Ui.U(8), y + Ui.U(8) + i * rowH, w - Ui.U(16), rowH - Ui.U(2));
                bool sel = i == controls.Weapon;
                if (sel) Ui.Fill(rr, new Color(0.2f, 0.5f, 0.65f, 0.45f));
                string key = wspec.PlayerSelectable ? $"[{i + 1}]" : "[自動]";
                string ammo = ws.Ammo < 0 ? "∞" : ws.Ammo.ToString();
                Color col = ws.Ammo == 0 ? Ui.Dim : (sel ? Color.white : Ui.Ink);
                Ui.Text(new Rect(rr.x + Ui.U(4), rr.y + Ui.U(3), rr.width, rr.height), $"{key} {wspec.Name}", 14, TextAnchor.UpperLeft, col, sel);
                Ui.Text(new Rect(rr.x, rr.y + Ui.U(3), rr.width - Ui.U(6), rr.height), ammo, 14, TextAnchor.UpperRight, col);
                if (ws.Cooldown > 0 && ws.Ammo != 0)
                    Ui.Bar(new Rect(rr.x + Ui.U(4), rr.yMax - Ui.U(4), rr.width - Ui.U(8), Ui.U(2)), 1f - ws.Cooldown / Mathf.Max(wspec.Reload, 0.01f), Ui.Warn, new Color(0, 0, 0, 0.3f));
            }
        }

        private void DrawCrosshair(CameraRig cam, UnitView own, Snapshot s)
        {
            float W = Screen.width, H = Screen.height;
            var spec = Specs.Of(own.Kind);
            var weapon = spec.Weapons[Mathf.Clamp(ControlsWeapon, 0, spec.Weapons.Length - 1)];

            if (cam.Mode != CameraMode.Tactical && !cam.PeriscopeView)
            {
                Vector2 c = new Vector2(W * 0.5f, H * 0.5f);
                Color col = new Color(0.85f, 1f, 0.9f, 0.9f);
                float g = Ui.U(6), l = Ui.U(14);
                Ui.Line(c + new Vector2(g, 0), c + new Vector2(g + l, 0), col, 1.5f);
                Ui.Line(c - new Vector2(g, 0), c - new Vector2(g + l, 0), col, 1.5f);
                Ui.Line(c + new Vector2(0, g), c + new Vector2(0, g + l), col, 1.5f);
                Ui.Fill(new Rect(c.x - Ui.U(1), c.y - Ui.U(1), Ui.U(2), Ui.U(2)), col);
            }

            // Range / time-of-flight readout under the crosshair.
            float dist = Vector3.Distance(own.Position, cam.AimPoint);
            string info = null;
            switch (weapon.Kind)
            {
                case WeaponKind.NavalGun:
                {
                    bool bear = World.GunCanBear(new Unit(0, own.Kind, own.Team, "") { Pos = V(own.Position), Heading = own.State.Heading }, V(cam.AimPoint));
                    float tof = dist / (Specs.ShellSpeed * 0.9f);
                    info = dist > weapon.Range ? $"射程外  {dist / 1000f:0.0} km" : $"距離 {dist / 1000f:0.0} km   弾着 {tof:0.0} 秒";
                    if (!bear) info = "射界外（艦尾方向）";
                    break;
                }
                case WeaponKind.HeavyTorpedo:
                    info = $"雷速 {Kt(Specs.TorpedoSpeed):0} ノット   射程 {weapon.Range / 1000f:0.0} km";
                    break;
                default:
                    if (weapon.NeedsLock) info = s.Own != null && s.Own.LockTargetId != 0 ? "ロックオン" : "目標なし ― 照準を目標へ";
                    break;
            }
            if (info != null && cam.Mode != CameraMode.Tactical)
                Ui.Text(new Rect(W * 0.5f - Ui.U(200), H * 0.5f + Ui.U(26), Ui.U(400), Ui.U(20)), info, 13, TextAnchor.MiddleCenter, new Color(0.85f, 1f, 0.9f, 0.85f));

            // Lock designator.
            int lockId = s.Own?.LockTargetId ?? 0;
            if (lockId != _lastLock)
            {
                if (lockId != 0) SoundBank.Instance?.PlayUi(Sfx.Lock, 0.4f);
                _lastLock = lockId;
            }
        }

        // Set by GameApp before Draw; avoids passing controls into every helper.
        public int ControlsWeapon;

        private static Vec3 V(Vector3 v) => new Vec3(v.x, v.y, v.z);

        private void DrawMarkers(WorldView world, CameraRig cam, Snapshot s)
        {
            var own = world.OwnUnit;
            int lockId = s.Own?.LockTargetId ?? 0;
            float W = Screen.width, H = Screen.height;
            foreach (var u in world.Units.Values)
            {
                if (!u.SeenThisFrame || u == own) continue;
                var spec = Specs.Of(u.Kind);
                Vector3 wp = u.Position + Vector3.up * (u.Kind == UnitKind.Fighter ? 6f : spec.Height + 6f);
                if (u.Kind == UnitKind.Submarine && u.State.Pos.y < -5f) wp.y = 2f; // show submerged contacts at the surface
                Vector3 sp = cam.Cam.WorldToScreenPoint(wp);
                bool friendly = u.Team == s.ViewerTeam;
                Color col = friendly ? Ui.Friendly : Ui.Hostile;
                if (!u.Alive) col = new Color(0.6f, 0.6f, 0.6f, 0.6f);
                float dist = own != null ? Vector3.Distance(own.Position, u.Position) : Vector3.Distance(cam.transform.position, u.Position);

                if (sp.z <= 0 || sp.x < 0 || sp.x > W || sp.y < 0 || sp.y > H)
                {
                    // Off-screen hostile: arrow on the screen edge.
                    if (!friendly && u.Alive && dist < 20000f && cam.Mode != CameraMode.Tactical)
                    {
                        Vector3 local = cam.transform.InverseTransformDirection(u.Position - cam.transform.position);
                        Vector2 dir = new Vector2(local.x, -local.y).normalized;
                        if (local.z < 0 && dir.sqrMagnitude < 0.01f) dir = Vector2.down;
                        Vector2 c = new Vector2(W * 0.5f, H * 0.5f);
                        float edge = Mathf.Min(W, H) * 0.42f;
                        Vector2 p = c + dir * edge;
                        Ui.Line(p - dir * Ui.U(14) + new Vector2(-dir.y, dir.x) * Ui.U(7), p, col, 2f);
                        Ui.Line(p - dir * Ui.U(14) - new Vector2(-dir.y, dir.x) * Ui.U(7), p, col, 2f);
                    }
                    continue;
                }
                Vector2 g = new Vector2(sp.x, H - sp.y);
                float size = Mathf.Clamp(2400f / Mathf.Max(dist, 1f) * Ui.S, Ui.U(14), Ui.U(46));
                bool locked = u.Id == lockId;
                if (locked)
                {
                    float pulse = 1f + 0.12f * Mathf.Sin(Time.time * 10f);
                    Ui.Brackets(g, size * 1.6f * pulse, Ui.Warn, 2.2f);
                    Ui.Text(new Rect(g.x - Ui.U(60), g.y - size - Ui.U(30), Ui.U(120), Ui.U(16)), "LOCK", 12, TextAnchor.MiddleCenter, Ui.Warn, true);
                }
                if (u.Kind == UnitKind.Submarine && u.State.Pos.y < -5f)
                {
                    // Sonar contact symbol (diamond).
                    float d = size * 0.45f;
                    Ui.Line(g + new Vector2(0, -d), g + new Vector2(d, 0), col, 1.5f);
                    Ui.Line(g + new Vector2(d, 0), g + new Vector2(0, d), col, 1.5f);
                    Ui.Line(g + new Vector2(0, d), g + new Vector2(-d, 0), col, 1.5f);
                    Ui.Line(g + new Vector2(-d, 0), g + new Vector2(0, -d), col, 1.5f);
                }
                else Ui.Brackets(g, size, col);

                string label = friendly || dist < 9000f ? u.Name : Specs.Of(u.Kind).DisplayName;
                Ui.Text(new Rect(g.x - Ui.U(90), g.y - size * 0.5f - Ui.U(20), Ui.U(180), Ui.U(16)), label, 12, TextAnchor.MiddleCenter, col);
                Ui.Text(new Rect(g.x - Ui.U(90), g.y + size * 0.5f + Ui.U(2), Ui.U(180), Ui.U(16)), $"{dist / 1000f:0.0} km", 11, TextAnchor.MiddleCenter, col);
                if (u.Alive && (dist < 8000f || locked))
                    Ui.Bar(new Rect(g.x - Ui.U(20), g.y + size * 0.5f + Ui.U(18), Ui.U(40), Ui.U(3)), u.State.Hp, col);
            }

            // Incoming torpedoes we can hear: a line on the water (danger!).
            foreach (var p in world.Projectiles.Values)
            {
                if (p.Kind != ProjectileKind.HeavyTorpedo && p.Kind != ProjectileKind.LightTorpedo) continue;
                if (p.Team == s.ViewerTeam) continue;
                Vector3 a = new Vector3(p.Position.x, 0.5f, p.Position.z);
                Vector3 b = a + new Vector3(p.Velocity.x, 0, p.Velocity.z) * 20f;
                Vector3 sa = cam.Cam.WorldToScreenPoint(a), sb = cam.Cam.WorldToScreenPoint(b);
                if (sa.z <= 0 || sb.z <= 0) continue;
                Ui.Line(new Vector2(sa.x, H - sa.y), new Vector2(sb.x, H - sb.y), new Color(1f, 0.85f, 0.2f, 0.9f), 2f);
                Ui.Text(new Rect(sa.x - Ui.U(30), H - sa.y + Ui.U(4), Ui.U(60), Ui.U(14)), "魚雷", 11, TextAnchor.MiddleCenter, Ui.Warn);
            }
        }

        private void DrawCompass(CameraRig cam, UnitView own)
        {
            float W = Screen.width;
            float w = Ui.U(520), h = Ui.U(34);
            var r = new Rect(W * 0.5f - w * 0.5f, Ui.U(12), w, h);
            Ui.Fill(r, new Color(0, 0, 0, 0.35f));
            float yawDeg = MathX.CompassDeg(cam.Yaw);
            float pxPerDeg = w / 120f;
            for (int d = -70; d <= 70; d++)
            {
                float deg = Mathf.Repeat(Mathf.Round(yawDeg) + d, 360f);
                if ((int)deg % 5 != 0) continue;
                float x = r.center.x + Mathf.DeltaAngle(yawDeg, deg) * pxPerDeg;
                if (x < r.x || x > r.xMax) continue;
                bool major = (int)deg % 15 == 0;
                Ui.Fill(new Rect(x, r.yMax - Ui.U(major ? 10 : 5), Mathf.Max(1, Ui.S), Ui.U(major ? 10 : 5)), Ui.Dim);
                if (major)
                {
                    string lab = deg == 0 ? "N" : deg == 90 ? "E" : deg == 180 ? "S" : deg == 270 ? "W" : ((int)deg).ToString("000");
                    Ui.Text(new Rect(x - Ui.U(20), r.y + Ui.U(1), Ui.U(40), Ui.U(16)), lab, 12, TextAnchor.UpperCenter, deg % 90 == 0 ? Ui.Ink : Ui.Dim);
                }
            }
            Ui.Fill(new Rect(r.center.x - Ui.U(1), r.y, Ui.U(2), h), Ui.Warn);
            if (own != null)
            {
                float hd = MathX.CompassDeg(own.State.Heading);
                float x = r.center.x + Mathf.DeltaAngle(yawDeg, hd) * pxPerDeg;
                if (x > r.x && x < r.xMax) Ui.Text(new Rect(x - Ui.U(10), r.yMax - Ui.U(2), Ui.U(20), Ui.U(16)), "▲", 12, TextAnchor.UpperCenter, Ui.Friendly);
            }
            Ui.Text(new Rect(r.center.x - Ui.U(30), r.yMax + Ui.U(12), Ui.U(60), Ui.U(16)), $"{yawDeg:000}", 12, TextAnchor.UpperCenter, Ui.Warn);
        }

        private void DrawRadar(WorldView world, CameraRig cam, Snapshot s, UnitView own)
        {
            float R = Ui.U(105);
            Vector2 c = new Vector2(Ui.U(16) + R, Ui.U(16) + R);
            if (InputAdapter.TouchMode) c.x += Ui.U(60);
            Ui.Fill(new Rect(c.x - R, c.y - R, R * 2, R * 2), new Color(0f, 0.08f, 0.06f, 0.55f));
            Ui.Circle(c, R, new Color(0.4f, 1f, 0.6f, 0.5f));
            Ui.Circle(c, R * 0.5f, new Color(0.4f, 1f, 0.6f, 0.2f), 32);
            Ui.Line(c - new Vector2(R, 0), c + new Vector2(R, 0), new Color(0.4f, 1f, 0.6f, 0.15f));
            Ui.Line(c - new Vector2(0, R), c + new Vector2(0, R), new Color(0.4f, 1f, 0.6f, 0.15f));
            Ui.Text(new Rect(c.x - R, c.y + R + Ui.U(2), R * 2, Ui.U(14)), $"N↑  {RadarRange / 1000f:0} km", 11, TextAnchor.UpperCenter, Ui.Dim);

            Vector3 center = own != null ? own.Position : cam.transform.position;
            float scale = R / RadarRange;
            Vector2 ToMap(Vector3 p) => c + new Vector2(p.x - center.x, -(p.z - center.z)) * scale;

            // Play-area boundary.
            float m = Specs.MapHalfSize;
            Vector2 b0 = ToMap(new Vector3(-m, 0, -m)), b1 = ToMap(new Vector3(m, 0, -m)), b2 = ToMap(new Vector3(m, 0, m)), b3 = ToMap(new Vector3(-m, 0, m));
            Color bc = new Color(1f, 0.5f, 0.3f, 0.4f);
            void Clip(Vector2 a, Vector2 b) { if ((a - c).magnitude < R * 1.4f || (b - c).magnitude < R * 1.4f) Ui.Line(a, b, bc); }
            Clip(b0, b1); Clip(b1, b2); Clip(b2, b3); Clip(b3, b0);

            // View direction.
            Vector2 vd = new Vector2(Mathf.Sin(cam.Yaw), -Mathf.Cos(cam.Yaw));
            Ui.Line(c, c + vd * R * 0.9f, new Color(1f, 0.85f, 0.3f, 0.35f));

            foreach (var u in world.Units.Values)
            {
                if (!u.SeenThisFrame) continue;
                Vector2 p = ToMap(u.Position);
                if ((p - c).magnitude > R) continue;
                bool friendly = u.Team == s.ViewerTeam;
                Color col = !u.Alive ? new Color(0.5f, 0.5f, 0.5f, 0.6f) : friendly ? Ui.Friendly : Ui.Hostile;
                if (u == own) col = Color.white;
                float sz = u.Kind == UnitKind.Fighter ? Ui.U(3) : Ui.U(5);
                if (u.Kind == UnitKind.Submarine && u.State.Pos.y < -5f)
                {
                    Ui.Line(p + new Vector2(0, -sz), p + new Vector2(sz, 0), col); Ui.Line(p + new Vector2(sz, 0), p + new Vector2(0, sz), col);
                    Ui.Line(p + new Vector2(0, sz), p + new Vector2(-sz, 0), col); Ui.Line(p + new Vector2(-sz, 0), p + new Vector2(0, -sz), col);
                }
                else Ui.Fill(new Rect(p.x - sz * 0.5f, p.y - sz * 0.5f, sz, sz), col);
                Vector2 hd = new Vector2(Mathf.Sin(u.State.Heading), -Mathf.Cos(u.State.Heading));
                if (u.Alive) Ui.Line(p, p + hd * Ui.U(u.Kind == UnitKind.Fighter ? 9 : 7), col);
            }
            foreach (var pv in world.Projectiles.Values)
            {
                if (pv.Kind == ProjectileKind.Shell || pv.Kind == ProjectileKind.Flare) continue;
                Vector2 p = ToMap(pv.Position);
                if ((p - c).magnitude > R) continue;
                Color col = pv.Team == s.ViewerTeam ? new Color(0.7f, 0.9f, 1f, 0.9f) : new Color(1f, 0.85f, 0.2f, 1f);
                Ui.Fill(new Rect(p.x - Ui.U(1.5f), p.y - Ui.U(1.5f), Ui.U(3), Ui.U(3)), col);
            }
        }

        private void DrawMatchInfo(WorldView world, Snapshot s, IGameSession session)
        {
            float W = Screen.width;
            float w = Ui.U(230);
            var r = new Rect(W - w - Ui.U(16), Ui.U(12), w, Ui.U(70));
            Ui.PanelBox(r);
            int t = Mathf.CeilToInt(s.TimeLeft);
            Ui.Text(new Rect(r.x, r.y + Ui.U(6), r.width, Ui.U(24)), $"{t / 60:00}:{t % 60:00}", 22, TextAnchor.UpperCenter, t < 60 ? Ui.Warn : Ui.Ink, true);
            int friendly = 0, enemy = 0;
            foreach (var u in world.Units.Values)
            {
                if (!u.Alive || !u.SeenThisFrame) continue;
                if (u.Team == s.ViewerTeam) friendly++; else enemy++;
            }
            string fn = s.ViewerTeam == Team.Blue ? "青軍" : "赤軍", en = s.ViewerTeam == Team.Blue ? "赤軍" : "青軍";
            Ui.Text(new Rect(r.x + Ui.U(10), r.y + Ui.U(40), r.width, Ui.U(20)), $"<color=#66bfff>{fn} {friendly}</color>   <color=#ff6a55>{en} 確認 {enemy}</color>", 14);
            if (session is NetSession ns)
                Ui.Text(new Rect(r.x, r.yMax + Ui.U(2), r.width - Ui.U(4), Ui.U(16)), $"RTT {ns.RoundTripMs:0} ms", 11, TextAnchor.UpperRight, Ui.Dim);
        }

        private void DrawFeed()
        {
            float now = Time.time;
            float y = Ui.U(120);
            float x = Screen.width - Ui.U(430);
            for (int i = _feed.Count - 1; i >= 0; i--)
            {
                if (_feed[i].Until < now) { _feed.RemoveAt(i); continue; }
            }
            foreach (var f in _feed)
            {
                float a = Mathf.Clamp01(f.Until - now);
                var c = f.Color; c.a = a;
                Ui.Text(new Rect(x, y, Ui.U(414), Ui.U(20)), f.Text, 14, TextAnchor.UpperRight, c);
                y += Ui.U(20);
            }
        }

        private void DrawWarnings(CameraRig cam, UnitView own)
        {
            float now = Time.time;
            float W = Screen.width, H = Screen.height;
            bool blink = Mathf.Repeat(now * 3f, 1f) < 0.6f;
            float y = H * 0.25f;
            if (own != null && now < _torpedoWarnUntil && blink)
            {
                Ui.Text(new Rect(0, y, W, Ui.U(34)), "魚雷接近！", 28, TextAnchor.MiddleCenter, Ui.Bad, true);
                y += Ui.U(36);
            }
            if (own != null && now < _missileWarnUntil && blink)
            {
                Ui.Text(new Rect(0, y, W, Ui.U(34)), own.Kind == UnitKind.Fighter ? "ミサイル警報 ― フレア [X]" : "対艦ミサイル接近！", 26, TextAnchor.MiddleCenter, Ui.Bad, true);
                y += Ui.U(36);
            }
            if ((now < _torpedoWarnUntil || now < _missileWarnUntil) && own != null)
            {
                // Threat bearing relative to the view.
                Vector3 d = _threatPos - own.Position;
                float rel = Mathf.Atan2(d.x, d.z) - cam.Yaw;
                Vector2 c = new Vector2(W * 0.5f, H * 0.5f);
                Vector2 dir = new Vector2(Mathf.Sin(rel), -Mathf.Cos(rel));
                Vector2 p = c + dir * Ui.U(120);
                Ui.Line(p, p + dir * Ui.U(26), Ui.Bad, 4f);
            }
            if (own != null && own.State.OutOfBounds)
                Ui.Text(new Rect(0, y, W, Ui.U(30)), "作戦海域外 ― 直ちに帰還してください", 20, TextAnchor.MiddleCenter, Ui.Warn, true);
            if (now < _hitUntil && _hitText != null)
                Ui.Text(new Rect(W * 0.5f + Ui.U(30), H * 0.5f - Ui.U(40), Ui.U(200), Ui.U(22)), _hitText, 16, TextAnchor.UpperLeft, Ui.Good, true);
        }

        private void DrawBanner()
        {
            if (_banner == null || Time.time > _bannerUntil) return;
            var c = _bannerColor;
            c.a = Mathf.Clamp01((_bannerUntil - Time.time) * 2f);
            Ui.Text(new Rect(0, Screen.height * 0.32f, Screen.width, Ui.U(40)), _banner, 30, TextAnchor.MiddleCenter, c, true);
        }

        private void DrawPeriscope(CameraRig cam, UnitView own)
        {
            float W = Screen.width, H = Screen.height;
            float r = Mathf.Min(W, H) * 0.46f;
            Vector2 c = new Vector2(W * 0.5f, H * 0.5f);
            // Black mask outside the eyepiece (approximated by bands).
            Ui.Fill(new Rect(0, 0, c.x - r, H), Color.black);
            Ui.Fill(new Rect(c.x + r, 0, W - c.x - r, H), Color.black);
            int bands = 40;
            for (int i = 0; i < bands; i++)
            {
                float y0 = c.y - r + i * (2f * r / bands);
                float yc = y0 + r / bands - c.y;
                float half = Mathf.Sqrt(Mathf.Max(0, r * r - yc * yc));
                Ui.Fill(new Rect(c.x - r, y0, r - half, 2f * r / bands + 1), Color.black);
                Ui.Fill(new Rect(c.x + half, y0, r - half, 2f * r / bands + 1), Color.black);
            }
            Ui.Fill(new Rect(0, 0, W, c.y - r), Color.black);
            Ui.Fill(new Rect(0, c.y + r, W, H - c.y - r), Color.black);
            Color ret = new Color(0.1f, 0.1f, 0.1f, 0.9f);
            Ui.Line(new Vector2(c.x - r, c.y), new Vector2(c.x + r, c.y), ret, 1.5f);
            Ui.Line(new Vector2(c.x, c.y - r * 0.4f), new Vector2(c.x, c.y + r), ret, 1.5f);
            for (int i = -8; i <= 8; i++)
            {
                if (i == 0) continue;
                float x = c.x + i * r * 0.1f;
                Ui.Line(new Vector2(x, c.y - Ui.U(i % 2 == 0 ? 10 : 5)), new Vector2(x, c.y + Ui.U(i % 2 == 0 ? 10 : 5)), ret, 1.2f);
            }
            Ui.Text(new Rect(c.x - r, c.y + r * 0.75f, r * 2, Ui.U(20)), $"方位 {MathX.CompassDeg(cam.Yaw):000}°   {(cam.Magnify ? "×6" : "×1.5")}", 14, TextAnchor.MiddleCenter, new Color(0.9f, 0.9f, 0.8f));
        }

        private void DrawTouch(PlayerControls controls)
        {
            foreach (var b in controls.Buttons)
            {
                if (!b.Visible) continue;
                Ui.Fill(b.Rect, b.Held ? new Color(0.3f, 0.6f, 0.75f, 0.55f) : new Color(0.05f, 0.12f, 0.16f, 0.45f));
                Ui.Frame(b.Rect, Ui.PanelLine);
                Ui.Text(b.Rect, b.Label, b == controls.BtnFire ? 22 : 15, TextAnchor.MiddleCenter, Ui.Ink, true);
            }
            if (controls.StickActive)
            {
                Ui.Circle(controls.StickOrigin, controls.StickRadius, new Color(1, 1, 1, 0.35f), 40, 2f);
                Vector2 k = controls.StickOrigin + Vector2.ClampMagnitude(controls.StickPos - controls.StickOrigin, controls.StickRadius);
                Ui.Fill(new Rect(k.x - Ui.U(22), k.y - Ui.U(22), Ui.U(44), Ui.U(44)), new Color(1, 1, 1, 0.35f));
            }
            else
            {
                Ui.Text(new Rect(Ui.U(30), Screen.height - Ui.U(60), Ui.U(300), Ui.U(20)), "左下をドラッグ：操艦／操縦", 13, TextAnchor.UpperLeft, Ui.Dim);
            }
        }

        public static void DrawHelp(UnitKind? kind)
        {
            float w = Ui.U(560), h = Ui.U(380);
            var r = new Rect(Screen.width * 0.5f - w * 0.5f, Screen.height * 0.5f - h * 0.5f, w, h);
            Ui.PanelBox(r);
            string common = "マウス：視点・照準（クリックで操作開始）   左クリック/Space：発射\n右クリック：拡大   ホイール：ズーム   1〜3：兵装選択   T：目標固定\nV：視点切替（追従→艦橋/潜望鏡/コックピット→戦術マップ）   M：戦術マップ\nEsc：メニュー   H：この説明を閉じる";
            string role = kind switch
            {
                UnitKind.Submarine => "【潜水艦】W/S：速力（テレグラフ）  A/D：舵  R/F：深度 浅く/深く\n深く静かに航行すると見つかりにくい。発射直後は位置が露見しやすい。\n潜望鏡深度(18m)以浅ではレーダーと目視に捕まる。",
                UnitKind.Fighter => "【航空機】機体は照準方向へ自動で向かう。W/S：推力  A/D：ロール  ↑↓：ピッチ\nX：フレア（ミサイル回避）  低空(60m未満)は艦の射撃レーダーに捕まりにくい。",
                _ => "【艦隊】W/S：速力（テレグラフ）  A/D：舵\n主砲は照準点へ弾道で着弾。対艦ミサイル/対潜ロケットは目標ロック。\n対空ミサイルと近接防御火器は自動で作動。",
            };
            Ui.Text(new Rect(r.x + Ui.U(18), r.y + Ui.U(14), w, Ui.U(24)), "操作方法", 20, TextAnchor.UpperLeft, Ui.Ink, true);
            Ui.Text(new Rect(r.x + Ui.U(18), r.y + Ui.U(52), w - Ui.U(36), Ui.U(120)), common, 14);
            Ui.Text(new Rect(r.x + Ui.U(18), r.y + Ui.U(170), w - Ui.U(36), Ui.U(120)), role, 14, TextAnchor.UpperLeft, Ui.Friendly);
            Ui.Text(new Rect(r.x + Ui.U(18), r.y + Ui.U(270), w - Ui.U(36), Ui.U(90)), "スマホ：左下ドラッグで操艦/操縦、右側ドラッグで視点、ボタンで発射・兵装・視点切替。\n勝利条件：敵の全ユニットを撃破（15分経過時は残存戦力で判定）。", 13, TextAnchor.UpperLeft, Ui.Dim);
        }
    }
}
