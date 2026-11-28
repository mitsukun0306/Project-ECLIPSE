using System.Collections.Generic;
using Eclipse.Core;
using UnityEngine;

namespace Eclipse.Client
{
    /// <summary>Engine telegraph orders (ships and submarines).</summary>
    public static class Telegraph
    {
        public static readonly float[] Stops = { -1f, -0.5f, 0f, 0.25f, 0.5f, 0.75f, 1f };
        public static readonly string[] Names = { "後進全速", "後進半速", "停止", "微速", "半速", "原速", "全速" };

        public static int Nearest(float throttle)
        {
            int best = 0;
            for (int i = 1; i < Stops.Length; i++)
                if (Mathf.Abs(Stops[i] - throttle) < Mathf.Abs(Stops[best] - throttle)) best = i;
            return best;
        }
    }

    public static class DepthOrders
    {
        public static readonly float[] Stops = { 0f, -18f, -40f, -60f, -100f, -150f, -200f };
        public static readonly string[] Names = { "浮上", "潜望鏡深度", "40m", "60m", "100m", "150m", "200m" };

        public static int Nearest(float depth)
        {
            int best = 0;
            for (int i = 1; i < Stops.Length; i++)
                if (Mathf.Abs(Stops[i] - depth) < Mathf.Abs(Stops[best] - depth)) best = i;
            return best;
        }
    }

    /// <summary>A touch button, laid out in screen pixels.</summary>
    public sealed class TouchButton
    {
        public string Label;
        public Rect Rect;
        public bool Held;
        public bool Pressed; // this frame
        public int Finger = -1;
        public bool Visible = true;
    }

    /// <summary>
    /// Builds a ControlInput from keyboard/mouse or touch, keeps persistent orders (throttle,
    /// depth, selected weapon) and drives the camera. Same output for offline and online play.
    /// </summary>
    public sealed class PlayerControls
    {
        public float Sensitivity = 1f;
        public bool InvertY;

        public float ThrottleOrder = 0.5f;
        public float DepthOrder = -60f;
        public int Weapon;
        public int StickyLock;
        public bool ShowHelp;
        public UnitKind? Kind;

        // Touch
        public readonly TouchButton BtnFire = new TouchButton { Label = "発射" };
        public readonly TouchButton BtnWeapon = new TouchButton { Label = "兵装" };
        public readonly TouchButton BtnView = new TouchButton { Label = "視点" };
        public readonly TouchButton BtnLock = new TouchButton { Label = "ロック" };
        public readonly TouchButton BtnUp = new TouchButton { Label = "▲" };
        public readonly TouchButton BtnDown = new TouchButton { Label = "▼" };
        public readonly TouchButton BtnFlare = new TouchButton { Label = "フレア" };
        public readonly TouchButton BtnZoom = new TouchButton { Label = "拡大" };
        public readonly TouchButton BtnMenu = new TouchButton { Label = "≡" };
        public IEnumerable<TouchButton> Buttons
        {
            get { yield return BtnFire; yield return BtnWeapon; yield return BtnView; yield return BtnLock; yield return BtnUp; yield return BtnDown; yield return BtnFlare; yield return BtnZoom; yield return BtnMenu; }
        }
        public Vector2 StickOrigin, StickPos;
        public bool StickActive;
        public float StickRadius = 90f;
        private int _stickFinger = -1, _lookFinger = -1;
        private float _repeat;

        public bool MenuRequested;

        public void ResetFor(UnitKind kind, float throttle, float depth)
        {
            Kind = kind;
            if (kind != UnitKind.Fighter && Mathf.Abs(throttle) < 0.1f) throttle = 0.5f; // start under way (半速)
            ThrottleOrder = kind == UnitKind.Fighter ? Mathf.Clamp01(throttle) : Telegraph.Stops[Telegraph.Nearest(throttle)];
            DepthOrder = depth;
            Weapon = 0;
            StickyLock = 0;
        }

        /// <summary>Lay out touch buttons for the current screen (pixels, origin top-left for GUI).</summary>
        public void Layout(float scale)
        {
            float w = Screen.width, h = Screen.height;
            float b = 96f * scale, gap = 14f * scale;
            StickRadius = 90f * scale;
            BtnFire.Rect = new Rect(w - b * 1.5f - gap * 2f, h - b * 1.5f - gap * 2f, b * 1.5f, b * 1.5f);
            BtnWeapon.Rect = new Rect(BtnFire.Rect.x - b - gap, h - b - gap * 2f, b, b);
            BtnLock.Rect = new Rect(BtnFire.Rect.x - b - gap, BtnWeapon.Rect.y - b - gap, b, b);
            BtnView.Rect = new Rect(w - b - gap * 2f, BtnFire.Rect.y - b * 0.75f - gap, b, b * 0.75f);
            BtnZoom.Rect = new Rect(BtnView.Rect.x - b - gap, BtnView.Rect.y, b, b * 0.75f);
            BtnUp.Rect = new Rect(w - b - gap * 2f, BtnView.Rect.y - b - gap, b, b * 0.8f);
            BtnDown.Rect = new Rect(BtnUp.Rect.x - b - gap, BtnUp.Rect.y, b, b * 0.8f);
            BtnFlare.Rect = BtnDown.Rect;
            BtnMenu.Rect = new Rect(gap, gap, b * 0.6f, b * 0.6f);

            bool sub = Kind == UnitKind.Submarine, air = Kind == UnitKind.Fighter;
            BtnUp.Visible = sub || air;
            BtnDown.Visible = sub;
            BtnFlare.Visible = air;
            BtnUp.Label = air ? "推力" : "浮上";
            BtnDown.Label = "潜航";
        }

        private void UpdateTouch()
        {
            foreach (var btn in Buttons) btn.Pressed = false;
            foreach (var t in InputAdapter.Touches)
            {
                // GUI space has y down; touch space has y up.
                Vector2 gui = new Vector2(t.Position.x, Screen.height - t.Position.y);
                if (t.Began)
                {
                    bool consumed = false;
                    foreach (var btn in Buttons)
                    {
                        if (!btn.Visible || !btn.Rect.Contains(gui)) continue;
                        btn.Finger = t.Id; btn.Held = true; btn.Pressed = true; consumed = true;
                        break;
                    }
                    if (consumed) continue;
                    if (gui.x < Screen.width * 0.4f && gui.y > Screen.height * 0.35f && _stickFinger < 0)
                    {
                        _stickFinger = t.Id; StickActive = true; StickOrigin = gui; StickPos = gui;
                    }
                    else if (_lookFinger < 0) _lookFinger = t.Id;
                }
                if (t.Id == _stickFinger) StickPos = gui;
                if (t.Ended)
                {
                    if (t.Id == _stickFinger) { _stickFinger = -1; StickActive = false; }
                    if (t.Id == _lookFinger) _lookFinger = -1;
                    foreach (var btn in Buttons) if (btn.Finger == t.Id) { btn.Finger = -1; btn.Held = false; }
                }
            }
        }

        public Vector2 Stick
        {
            get
            {
                if (!StickActive) return Vector2.zero;
                Vector2 d = (StickPos - StickOrigin) / StickRadius;
                d.y = -d.y; // up on screen = forward
                return Vector2.ClampMagnitude(d, 1f);
            }
        }

        /// <summary>Read devices, update the camera, return the command for this frame.</summary>
        public ControlInput Update(CameraRig cam, Snapshot latest, bool cursorLocked, bool acceptInput, float dt)
        {
            MenuRequested = false;
            bool touch = InputAdapter.TouchMode;
            if (touch) UpdateTouch();
            var input = new ControlInput { Throttle = ThrottleOrder, OrderedDepth = DepthOrder, AimDir = Vector3ToVec(cam.AimDir), AimPoint = Vector3ToVec(cam.AimPoint) };
            if (!acceptInput) return input;

            // ---------------- camera
            Vector2 look = Vector2.zero;
            float k = Sensitivity * 0.0022f * (cam.Magnify ? 0.3f : 1f);
            if (cursorLocked) look += InputAdapter.MouseDelta * k;
            else if (InputAdapter.MouseButton(1) && cam.Mode != CameraMode.Tactical) look += InputAdapter.MouseDelta * k;
            if (touch && _lookFinger >= 0)
            {
                foreach (var t in InputAdapter.Touches) if (t.Id == _lookFinger) look += t.Delta * k * 1.3f;
            }
            if (InvertY) look.y = -look.y;
            cam.Look(look);
            if (InputAdapter.Scroll != 0) cam.Zoom = Mathf.Clamp(cam.Zoom * (InputAdapter.Scroll > 0 ? 0.88f : 1.14f), 0.4f, 6f);
            cam.Magnify = (cursorLocked && InputAdapter.MouseButton(1)) || BtnZoom.Held;
            if (InputAdapter.KeyDown(KeyId.V) || BtnView.Pressed) cam.CycleMode();
            if (InputAdapter.KeyDown(KeyId.M)) cam.Mode = cam.Mode == CameraMode.Tactical ? CameraMode.Chase : CameraMode.Tactical;
            if (InputAdapter.KeyDown(KeyId.H)) ShowHelp = !ShowHelp;
            if (InputAdapter.KeyDown(KeyId.Escape) || BtnMenu.Pressed) MenuRequested = true;

            if (Kind == null) return input;
            var kind = Kind.Value;
            var stick = Stick;

            // ---------------- weapons
            var own = latest?.Own;
            int nWeapons = own != null ? own.Weapons.Length : 0;
            for (int i = 0; i < 4; i++)
                if (InputAdapter.KeyDown(KeyId.Alpha1 + i) && i < nWeapons && IsSelectable(kind, i)) Weapon = i;
            if (BtnWeapon.Pressed && nWeapons > 0)
            {
                for (int n = 1; n <= nWeapons; n++)
                {
                    int i = (Weapon + n) % nWeapons;
                    if (IsSelectable(kind, i)) { Weapon = i; break; }
                }
            }
            if (InputAdapter.KeyDown(KeyId.T) || BtnLock.Pressed)
                StickyLock = StickyLock != 0 ? 0 : (own?.LockTargetId ?? 0);
            if (StickyLock != 0 && latest != null && !latest.TryGetUnit(StickyLock, out _)) StickyLock = 0;

            bool tacticalClick = cam.Mode == CameraMode.Tactical && !cursorLocked && InputAdapter.MouseButton(0);
            input.Fire = (cursorLocked && InputAdapter.MouseButton(0)) || InputAdapter.Key(KeyId.Space) || tacticalClick || BtnFire.Held;
            input.Flare = InputAdapter.KeyDown(KeyId.X) || BtnFlare.Pressed;
            input.Weapon = (byte)Weapon;
            input.LockTargetId = StickyLock;

            // ---------------- movement
            if (kind == UnitKind.Fighter)
            {
                float thr = 0f;
                if (InputAdapter.Key(KeyId.W) || InputAdapter.Key(KeyId.LeftShift)) thr += 1f;
                if (InputAdapter.Key(KeyId.S) || InputAdapter.Key(KeyId.LeftCtrl)) thr -= 1f;
                if (BtnUp.Held) thr += 1f;
                ThrottleOrder = Mathf.Clamp01(ThrottleOrder + thr * 0.6f * dt);
                if (touch && !BtnUp.Held && thr == 0f && ThrottleOrder > 0.6f && !InputAdapter.HasMouse) ThrottleOrder -= 0.1f * dt;

                float roll = 0f, pitch = 0f;
                if (InputAdapter.Key(KeyId.A)) roll -= 1f;
                if (InputAdapter.Key(KeyId.D)) roll += 1f;
                if (InputAdapter.Key(KeyId.Up)) pitch -= 1f;
                if (InputAdapter.Key(KeyId.Down)) pitch += 1f;
                roll += stick.x;
                pitch -= stick.y; // stick forward = nose down (flight convention)
                input.Roll = Mathf.Clamp(roll, -1f, 1f);
                input.Pitch = Mathf.Clamp(pitch, -1f, 1f);
                input.SteerToAim = cam.Mode != CameraMode.Tactical;
                input.Throttle = ThrottleOrder;
            }
            else
            {
                _repeat -= dt;
                int stop = Telegraph.Nearest(ThrottleOrder);
                if (InputAdapter.KeyDown(KeyId.W)) stop++;
                if (InputAdapter.KeyDown(KeyId.S)) stop--;
                if (StickActive && Mathf.Abs(stick.y) > 0.6f && _repeat <= 0f) { stop += stick.y > 0 ? 1 : -1; _repeat = 0.45f; }
                stop = Mathf.Clamp(stop, 0, Telegraph.Stops.Length - 1);
                ThrottleOrder = Telegraph.Stops[stop];

                float rudder = 0f;
                if (InputAdapter.Key(KeyId.A)) rudder -= 1f;
                if (InputAdapter.Key(KeyId.D)) rudder += 1f;
                rudder += Mathf.Abs(stick.x) > 0.15f ? stick.x : 0f;
                input.Rudder = Mathf.Clamp(rudder, -1f, 1f);
                input.Throttle = ThrottleOrder;

                if (kind == UnitKind.Submarine)
                {
                    int d = DepthOrders.Nearest(DepthOrder);
                    if (InputAdapter.KeyDown(KeyId.R) || BtnUp.Pressed) d--;
                    if (InputAdapter.KeyDown(KeyId.F) || BtnDown.Pressed) d++;
                    d = Mathf.Clamp(d, 0, DepthOrders.Stops.Length - 1);
                    DepthOrder = DepthOrders.Stops[d];
                    input.OrderedDepth = DepthOrder;
                }
            }
            return input;
        }

        private static bool IsSelectable(UnitKind kind, int index)
        {
            var w = Specs.Of(kind).Weapons;
            return index < w.Length && w[index].PlayerSelectable;
        }

        private static Vec3 Vector3ToVec(Vector3 v) => new Vec3(v.x, v.y, v.z);
    }
}
