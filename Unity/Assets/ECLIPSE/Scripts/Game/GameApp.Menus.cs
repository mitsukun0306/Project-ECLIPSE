using Eclipse.Core;
using UnityEngine;

namespace Eclipse.Client
{
    public sealed partial class GameApp
    {
        private static readonly string[] RoleNames = { "艦隊", "潜水艦", "航空機" };
        private static readonly string[] RoleDescriptions =
        {
            "旗艦の駆逐艦を指揮。主砲・対艦ミサイル・対潜ロケットで水上と水中の敵を叩く。対空防御は自動。",
            "静かに忍び寄り魚雷で艦艇を沈める。深く遅いほど見つかりにくいが、撃てば位置が漏れる。",
            "戦闘攻撃機で制空と対艦攻撃。艦の対空ミサイルにはフレアと低空飛行で対抗する。",
        };
        private static readonly string[] SkillNames = { "やさしい", "ふつう", "むずかしい" };

        private void OnGUI()
        {
            Ui.Begin();
            switch (_screen)
            {
                case AppScreen.Title: DrawTitle(); break;
                case AppScreen.Offline: DrawOffline(); break;
                case AppScreen.Online: DrawOnline(); break;
                case AppScreen.Lobby: DrawLobby(); break;
                case AppScreen.Settings: DrawSettings(); break;
                case AppScreen.Help: DrawHelpScreen(); break;
                case AppScreen.Playing: DrawPlaying(); break;
            }
        }

        private Rect Center(float w, float h, float yOffset = 0f) =>
            new Rect(Screen.width * 0.5f - Ui.U(w) * 0.5f, Screen.height * 0.5f - Ui.U(h) * 0.5f + Ui.U(yOffset), Ui.U(w), Ui.U(h));

        private void DrawLogo(float y)
        {
            float W = Screen.width;
            Ui.Text(new Rect(0, y, W, Ui.U(70)), "PROJECT ECLIPSE", 54, TextAnchor.MiddleCenter, Color.white, true);
            Ui.Text(new Rect(0, y + Ui.U(66), W, Ui.U(24)), "現代海戦シミュレーション ― ブラウザ試作版", 16, TextAnchor.MiddleCenter, Ui.Dim);
        }

        private void DrawTitle()
        {
            if (_attract != null && _attract.Match.World.Phase == MatchPhase.Ended && _attract.Match.World.Time > 30f) StartAttract();
            Ui.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0.02f, 0.04f, 0.25f));
            DrawLogo(Screen.height * 0.16f);
            var r = Center(340, 300, 80);
            float bh = Ui.U(52), gap = Ui.U(12);
            if (Ui.Button(new Rect(r.x, r.y, r.width, bh), "オフライン対戦（AI）")) _screen = AppScreen.Offline;
            if (Ui.Button(new Rect(r.x, r.y + (bh + gap), r.width, bh), "オンライン対戦")) _screen = AppScreen.Online;
            if (Ui.Button(new Rect(r.x, r.y + (bh + gap) * 2, r.width, bh), "操作方法")) { _returnScreen = AppScreen.Title; _screen = AppScreen.Help; }
            if (Ui.Button(new Rect(r.x, r.y + (bh + gap) * 3, r.width, bh), "設定")) { _returnScreen = AppScreen.Title; _screen = AppScreen.Settings; }
            Ui.Text(new Rect(Ui.U(12), Screen.height - Ui.U(26), Ui.U(500), Ui.U(20)), $"v0.1 prototype  ·  protocol v{Protocol.Version}  ·  {Application.platform}", 12, TextAnchor.LowerLeft, Ui.Dim);
        }

        private void DrawOffline()
        {
            var r = Center(760, 520);
            Ui.PanelBox(r);
            float x = r.x + Ui.U(28), y = r.y + Ui.U(20), w = r.width - Ui.U(56);
            Ui.Text(new Rect(x, y, w, Ui.U(30)), "オフライン対戦 ― 出撃準備", 24, TextAnchor.UpperLeft, Color.white, true);
            y += Ui.U(50);

            Ui.Text(new Rect(x, y, w, Ui.U(20)), "所属", 15, TextAnchor.UpperLeft, Ui.Dim);
            y += Ui.U(24);
            float bw = (w - Ui.U(12)) / 2f, bh = Ui.U(44);
            if (Ui.Button(new Rect(x, y, bw, bh), "<color=#66bfff>青軍</color>", _pickTeam == Team.Blue)) _pickTeam = Team.Blue;
            if (Ui.Button(new Rect(x + bw + Ui.U(12), y, bw, bh), "<color=#ff7a66>赤軍</color>", _pickTeam == Team.Red)) _pickTeam = Team.Red;
            y += bh + Ui.U(18);

            Ui.Text(new Rect(x, y, w, Ui.U(20)), "役割", 15, TextAnchor.UpperLeft, Ui.Dim);
            y += Ui.U(24);
            float rw = (w - Ui.U(24)) / 3f;
            for (int i = 0; i < 3; i++)
                if (Ui.Button(new Rect(x + i * (rw + Ui.U(12)), y, rw, bh), RoleNames[i], (int)_pickRole == i)) _pickRole = (Role)i;
            y += bh + Ui.U(8);
            Ui.Text(new Rect(x, y, w, Ui.U(40)), RoleDescriptions[(int)_pickRole], 14, TextAnchor.UpperLeft, Ui.Ink);
            y += Ui.U(46);

            Ui.Text(new Rect(x, y, w, Ui.U(20)), "AIの強さ", 15, TextAnchor.UpperLeft, Ui.Dim);
            y += Ui.U(24);
            for (int i = 0; i < 3; i++)
                if (Ui.Button(new Rect(x + i * (rw + Ui.U(12)), y, rw, Ui.U(38)), SkillNames[i], (int)_pickSkill == i)) _pickSkill = (AiSkill)i;

            float by = r.yMax - Ui.U(70);
            if (Ui.Button(new Rect(x, by, Ui.U(160), Ui.U(48)), "戻る")) _screen = AppScreen.Title;
            if (Ui.Button(new Rect(r.xMax - Ui.U(28) - Ui.U(240), by, Ui.U(240), Ui.U(48)), "<b>出撃</b>")) StartOffline();
        }

        private void DrawOnline()
        {
            var r = Center(640, 430);
            Ui.PanelBox(r);
            float x = r.x + Ui.U(28), y = r.y + Ui.U(20), w = r.width - Ui.U(56);
            Ui.Text(new Rect(x, y, w, Ui.U(30)), "オンライン対戦", 24, TextAnchor.UpperLeft, Color.white, true);
            y += Ui.U(50);
            Ui.Text(new Rect(x, y, Ui.U(140), Ui.U(30)), "プレイヤー名", 15, TextAnchor.MiddleLeft, Ui.Dim);
            _settings.PlayerName = Ui.Field(new Rect(x + Ui.U(140), y, w - Ui.U(140), Ui.U(34)), _settings.PlayerName, Protocol.MaxNameLength);
            y += Ui.U(46);
            Ui.Text(new Rect(x, y, Ui.U(140), Ui.U(30)), "サーバー", 15, TextAnchor.MiddleLeft, Ui.Dim);
            _settings.ServerUrl = Ui.Field(new Rect(x + Ui.U(140), y, w - Ui.U(140), Ui.U(34)), _settings.ServerUrl, 200);
            y += Ui.U(52);

            bool connected = _net != null && (_net.Phase == NetPhase.Connected || _net.Phase == NetPhase.InRoom);
            bool connecting = _net != null && _net.Phase == NetPhase.Connecting;
            if (!connected)
            {
                if (Ui.Button(new Rect(x, y, w, Ui.U(48)), connecting ? "接続中…" : "サーバーに接続") && !connecting)
                {
                    _settings.Save();
                    _net?.Dispose();
                    _net = new NetSession(_settings.ServerUrl.Trim(), _settings.PlayerName);
                }
            }
            else
            {
                if (Ui.Button(new Rect(x, y, w, Ui.U(48)), "ルームを作成")) _net.CreateRoom();
                y += Ui.U(60);
                Ui.Text(new Rect(x, y, Ui.U(140), Ui.U(34)), "ルームコード", 15, TextAnchor.MiddleLeft, Ui.Dim);
                _joinCode = Ui.Field(new Rect(x + Ui.U(140), y, Ui.U(180), Ui.U(36)), _joinCode, 8).ToUpperInvariant();
                if (Ui.Button(new Rect(x + Ui.U(332), y, w - Ui.U(332), Ui.U(36)), "参加") && _joinCode.Trim().Length > 0) _net.JoinRoom(_joinCode);
                if (_net.Phase == NetPhase.InRoom) _screen = AppScreen.Lobby;
            }

            string status = _net == null ? "未接続" : _net.Phase switch
            {
                NetPhase.Connecting => "接続中…",
                NetPhase.Connected => "接続済み",
                NetPhase.InRoom => "ルーム参加中",
                NetPhase.InMatch => "試合中",
                _ => "切断",
            };
            Ui.Text(new Rect(x, r.yMax - Ui.U(110), w, Ui.U(20)), "状態：" + status, 14, TextAnchor.UpperLeft, Ui.Dim);
            if (_net?.LastError != null) Ui.Text(new Rect(x, r.yMax - Ui.U(88), w, Ui.U(20)), _net.LastError, 14, TextAnchor.UpperLeft, Ui.Bad);
            if (Ui.Button(new Rect(x, r.yMax - Ui.U(62), Ui.U(160), Ui.U(44)), "戻る"))
            {
                _net?.Dispose();
                _net = null;
                _screen = AppScreen.Title;
            }
        }

        private void DrawLobby()
        {
            if (_net == null || _net.Room == null) { _screen = AppScreen.Online; return; }
            var room = _net.Room;
            var r = Center(900, 560);
            Ui.PanelBox(r);
            float x = r.x + Ui.U(28), y = r.y + Ui.U(18), w = r.width - Ui.U(56);
            Ui.Text(new Rect(x, y, w, Ui.U(30)), "ブリーフィングルーム", 24, TextAnchor.UpperLeft, Color.white, true);
            Ui.Text(new Rect(x, y, w, Ui.U(30)), $"ルームコード  <b><color=#ffd36b>{room.Code}</color></b>", 22, TextAnchor.UpperRight);
            y += Ui.U(44);
            Ui.Text(new Rect(x, y, w, Ui.U(20)), "空いている役割はAIが担当します。枠をクリックして役割を変更。", 14, TextAnchor.UpperLeft, Ui.Dim);
            y += Ui.U(30);

            float colW = (w - Ui.U(20)) / 2f;
            for (int t = 0; t < 2; t++)
            {
                var team = (Team)t;
                float cx = x + t * (colW + Ui.U(20));
                float cy = y;
                Ui.Text(new Rect(cx, cy, colW, Ui.U(26)), team == Team.Blue ? "<color=#66bfff>青軍</color>" : "<color=#ff7a66>赤軍</color>", 20, TextAnchor.UpperLeft, Color.white, true);
                cy += Ui.U(32);
                for (int ri = 0; ri < 3; ri++)
                {
                    var role = (Role)ri;
                    int cap = Scenario.Capacity(role);
                    var names = new System.Collections.Generic.List<string>();
                    foreach (var p in room.Players)
                        if (p.Team == team && p.Role == role) names.Add(p.Id == _net.PlayerId ? $"<b>{p.Name}</b>（あなた）" : p.Name);
                    while (names.Count < cap) names.Add("<color=#7f95a0>AI</color>");
                    var slot = new Rect(cx, cy, colW, Ui.U(30 + 22 * cap));
                    bool mine = _net.LocalTeam == team && _net.LocalRole == role;
                    if (Ui.Button(slot, "", mine) && !mine) _net.SelectSlot(team, role);
                    Ui.Text(new Rect(slot.x + Ui.U(12), slot.y + Ui.U(6), colW, Ui.U(22)), $"{RoleNames[ri]}  <color=#9fb8c4>({cap}枠)</color>", 16, TextAnchor.UpperLeft, Ui.Ink, true);
                    for (int i = 0; i < names.Count; i++)
                        Ui.Text(new Rect(slot.x + Ui.U(26), slot.y + Ui.U(30 + 22 * i), colW, Ui.U(20)), names[i], 14);
                    cy += slot.height + Ui.U(10);
                }
            }

            float by = r.yMax - Ui.U(66);
            if (Ui.Button(new Rect(x, by, Ui.U(160), Ui.U(46)), "退出"))
            {
                _net.LeaveRoom();
                _screen = AppScreen.Online;
            }
            if (_net.IsHost)
            {
                float sx = x + Ui.U(190);
                Ui.Text(new Rect(sx, by - Ui.U(24), Ui.U(200), Ui.U(20)), "AIの強さ", 13, TextAnchor.UpperLeft, Ui.Dim);
                for (int i = 0; i < 3; i++)
                    if (Ui.Button(new Rect(sx + i * Ui.U(112), by, Ui.U(104), Ui.U(46)), SkillNames[i], (int)_pickSkill == i)) _pickSkill = (AiSkill)i;
                if (Ui.Button(new Rect(r.xMax - Ui.U(28) - Ui.U(220), by, Ui.U(220), Ui.U(46)), "<b>作戦開始</b>")) _net.StartMatch(_pickSkill);
            }
            else Ui.Text(new Rect(x, by, w, Ui.U(46)), "ホストの開始を待っています…", 16, TextAnchor.MiddleRight, Ui.Dim);
            if (_net.LastError != null) Ui.Text(new Rect(x, r.yMax + Ui.U(6), w, Ui.U(20)), _net.LastError, 14, TextAnchor.UpperLeft, Ui.Bad);
        }

        private void DrawSettings()
        {
            var r = Center(600, 470);
            Ui.PanelBox(r);
            float x = r.x + Ui.U(28), y = r.y + Ui.U(20), w = r.width - Ui.U(56);
            Ui.Text(new Rect(x, y, w, Ui.U(30)), "設定", 24, TextAnchor.UpperLeft, Color.white, true);
            y += Ui.U(54);
            Ui.Text(new Rect(x, y, Ui.U(160), Ui.U(30)), "プレイヤー名", 15, TextAnchor.MiddleLeft, Ui.Dim);
            _settings.PlayerName = Ui.Field(new Rect(x + Ui.U(170), y, w - Ui.U(170), Ui.U(34)), _settings.PlayerName, Protocol.MaxNameLength);
            y += Ui.U(50);
            Ui.Text(new Rect(x, y, Ui.U(160), Ui.U(24)), $"視点感度  {_settings.Sensitivity:0.00}", 15, TextAnchor.MiddleLeft, Ui.Dim);
            _settings.Sensitivity = Ui.Slider(new Rect(x + Ui.U(170), y + Ui.U(8), w - Ui.U(170), Ui.U(20)), _settings.Sensitivity, 0.2f, 3f);
            y += Ui.U(44);
            Ui.Text(new Rect(x, y, Ui.U(160), Ui.U(24)), $"音量  {_settings.Volume * 100f:0}%", 15, TextAnchor.MiddleLeft, Ui.Dim);
            _settings.Volume = Ui.Slider(new Rect(x + Ui.U(170), y + Ui.U(8), w - Ui.U(170), Ui.U(20)), _settings.Volume, 0f, 1f);
            y += Ui.U(44);
            if (Ui.Button(new Rect(x, y, w, Ui.U(40)), _settings.InvertY ? "上下操作：反転" : "上下操作：標準", _settings.InvertY)) _settings.InvertY = !_settings.InvertY;
            y += Ui.U(54);
            Ui.Text(new Rect(x, y, w, Ui.U(20)), "画質", 15, TextAnchor.UpperLeft, Ui.Dim);
            y += Ui.U(24);
            string[] q = { "低（30fps）", "中", "高" };
            float qw = (w - Ui.U(24)) / 3f;
            for (int i = 0; i < 3; i++)
                if (Ui.Button(new Rect(x + i * (qw + Ui.U(12)), y, qw, Ui.U(40)), q[i], _settings.Quality == i)) _settings.Quality = i;

            if (Ui.Button(new Rect(x, r.yMax - Ui.U(66), Ui.U(200), Ui.U(46)), "保存して戻る"))
            {
                _settings.Save();
                _settings.Apply();
                _controls.Sensitivity = _settings.Sensitivity;
                _controls.InvertY = _settings.InvertY;
                _screen = _returnScreen;
            }
        }

        private void DrawHelpScreen()
        {
            Hud.DrawHelp(_session != null ? _controls.Kind : null);
            if (Ui.Button(new Rect(Screen.width * 0.5f - Ui.U(100), Screen.height * 0.5f + Ui.U(210), Ui.U(200), Ui.U(44)), "戻る")) _screen = _returnScreen;
        }

        private void DrawPlaying()
        {
            _hud.ControlsWeapon = _controls.Weapon;
            if (InputAdapter.TouchMode) _controls.Layout(Ui.S);
            _hud.Draw(_view, _rig, _controls, _session);

            var s = _view.Latest;
            if (s != null && s.Phase == MatchPhase.Ended) { DrawResult(s); return; }
            if (_session == null) return;
            if (s == null)
            {
                Ui.Text(new Rect(0, Screen.height * 0.5f, Screen.width, Ui.U(30)), "戦況を受信中…", 18, TextAnchor.MiddleCenter, Ui.Dim);
            }
            else if (!_cursorLocked && !_menuOpen && !InputAdapter.TouchMode && _rig.Mode != CameraMode.Tactical)
            {
                Ui.Text(new Rect(0, Screen.height * 0.62f, Screen.width, Ui.U(24)), "画面をクリックして操作開始（マウスで照準）", 15, TextAnchor.MiddleCenter, new Color(1, 1, 1, 0.8f));
            }
            if (_menuOpen) DrawPauseMenu();
        }

        private void DrawPauseMenu()
        {
            Ui.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, 0.45f));
            var r = Center(360, 330);
            Ui.PanelBox(r);
            float x = r.x + Ui.U(24), y = r.y + Ui.U(20), w = r.width - Ui.U(48), bh = Ui.U(48), gap = Ui.U(12);
            Ui.Text(new Rect(x, y, w, Ui.U(30)), _session is LocalSession ? "一時停止" : "メニュー（試合は継続中）", 20, TextAnchor.UpperCenter, Color.white, true);
            y += Ui.U(48);
            if (Ui.Button(new Rect(x, y, w, bh), "再開")) _menuOpen = false;
            y += bh + gap;
            if (Ui.Button(new Rect(x, y, w, bh), _controls.ShowHelp ? "操作説明を隠す" : "操作説明を表示")) _controls.ShowHelp = !_controls.ShowHelp;
            y += bh + gap;
            if (Ui.Button(new Rect(x, y, w, bh), "試合を離れる"))
            {
                if (_session == _net && _net != null) { _net.LeaveRoom(); }
                EndMatch(true);
            }
        }

        private void DrawResult(Snapshot s)
        {
            float W = Screen.width, H = Screen.height;
            Ui.Fill(new Rect(0, 0, W, H), new Color(0, 0, 0, 0.35f));
            string title; Color col;
            if (s.Winner == 2) { title = "引き分け"; col = Ui.Warn; }
            else if (s.Winner == (byte)s.ViewerTeam) { title = "作戦成功 ― 勝利"; col = Ui.Good; }
            else { title = "作戦失敗 ― 敗北"; col = Ui.Bad; }
            var r = Center(640, 470);
            Ui.PanelBox(r);
            Ui.Text(new Rect(r.x, r.y + Ui.U(20), r.width, Ui.U(44)), title, 34, TextAnchor.UpperCenter, col, true);
            float y = r.y + Ui.U(84);
            float x = r.x + Ui.U(30);
            Ui.Text(new Rect(x, y, r.width, Ui.U(20)), "ユニット                      状態        撃破", 13, TextAnchor.UpperLeft, Ui.Dim);
            y += Ui.U(22);
            foreach (var u in s.Units)
            {
                if (y > r.yMax - Ui.U(90)) break;
                Color c = u.Team == s.ViewerTeam ? Ui.Friendly : Ui.Hostile;
                Ui.Text(new Rect(x, y, Ui.U(260), Ui.U(20)), $"{u.Name}  <color=#9fb8c4>{Specs.Of(u.Kind).DisplayName}</color>", 14, TextAnchor.UpperLeft, c);
                Ui.Text(new Rect(x + Ui.U(270), y, Ui.U(100), Ui.U(20)), u.Alive ? $"健在 {u.Hp * 100f:0}%" : "喪失", 14, TextAnchor.UpperLeft, u.Alive ? Ui.Ink : Ui.Dim);
                Ui.Text(new Rect(x + Ui.U(380), y, Ui.U(60), Ui.U(20)), u.Kills.ToString(), 14, TextAnchor.UpperLeft);
                y += Ui.U(20);
            }
            float by = r.yMax - Ui.U(66);
            if (_session is LocalSession)
            {
                if (Ui.Button(new Rect(r.x + Ui.U(30), by, Ui.U(200), Ui.U(46)), "もう一度")) StartOffline();
                if (Ui.Button(new Rect(r.xMax - Ui.U(230), by, Ui.U(200), Ui.U(46)), "メニューへ")) EndMatch(true);
            }
            else
            {
                Ui.Text(new Rect(r.x, by, r.width, Ui.U(46)), "まもなくブリーフィングルームへ戻ります…", 15, TextAnchor.MiddleCenter, Ui.Dim);
            }
        }
    }
}
