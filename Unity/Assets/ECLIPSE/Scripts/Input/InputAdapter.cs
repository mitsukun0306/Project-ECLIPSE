using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
#endif

namespace Eclipse.Client
{
    public enum KeyId
    {
        W, A, S, D, Q, E, R, F, T, V, C, X, Z, G, H, M, B,
        Space, LeftShift, LeftCtrl, Tab, Escape, Enter,
        Alpha1, Alpha2, Alpha3, Alpha4,
        Up, Down, Left, Right,
    }

    public struct TouchPoint
    {
        public int Id;
        public Vector2 Position;   // pixels, origin bottom-left (same as Input.mousePosition)
        public Vector2 Delta;
        public bool Began;
        public bool Ended;
    }

    /// <summary>
    /// Thin wrapper so gameplay code works with either the legacy Input Manager or the
    /// Input System package, whichever the project has enabled (Player Settings > Active Input Handling).
    /// </summary>
    public static class InputAdapter
    {
        private static readonly List<TouchPoint> _touches = new List<TouchPoint>();
        private static int _touchFrame = -1;

#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        private static Key Map(KeyId k)
        {
            switch (k)
            {
                case KeyId.W: return Key.W; case KeyId.A: return Key.A; case KeyId.S: return Key.S; case KeyId.D: return Key.D;
                case KeyId.Q: return Key.Q; case KeyId.E: return Key.E; case KeyId.R: return Key.R; case KeyId.F: return Key.F;
                case KeyId.T: return Key.T; case KeyId.V: return Key.V; case KeyId.C: return Key.C; case KeyId.X: return Key.X;
                case KeyId.Z: return Key.Z; case KeyId.G: return Key.G; case KeyId.H: return Key.H; case KeyId.M: return Key.M;
                case KeyId.B: return Key.B;
                case KeyId.Space: return Key.Space; case KeyId.LeftShift: return Key.LeftShift; case KeyId.LeftCtrl: return Key.LeftCtrl;
                case KeyId.Tab: return Key.Tab; case KeyId.Escape: return Key.Escape; case KeyId.Enter: return Key.Enter;
                case KeyId.Alpha1: return Key.Digit1; case KeyId.Alpha2: return Key.Digit2; case KeyId.Alpha3: return Key.Digit3; case KeyId.Alpha4: return Key.Digit4;
                case KeyId.Up: return Key.UpArrow; case KeyId.Down: return Key.DownArrow; case KeyId.Left: return Key.LeftArrow; case KeyId.Right: return Key.RightArrow;
            }
            return Key.None;
        }

        public static bool Key(KeyId k) => Keyboard.current != null && Keyboard.current[Map(k)].isPressed;
        public static bool KeyDown(KeyId k) => Keyboard.current != null && Keyboard.current[Map(k)].wasPressedThisFrame;
        public static Vector2 MousePosition => Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
        public static Vector2 MouseDelta => Mouse.current != null ? Mouse.current.delta.ReadValue() : Vector2.zero;
        public static float Scroll => Mouse.current != null ? Mouse.current.scroll.ReadValue().y / 120f : 0f;
        public static bool HasMouse => Mouse.current != null;

        private static ButtonControl Button(int b)
        {
            if (Mouse.current == null) return null;
            return b == 0 ? Mouse.current.leftButton : b == 1 ? Mouse.current.rightButton : Mouse.current.middleButton;
        }
        public static bool MouseButton(int b) { var c = Button(b); return c != null && c.isPressed; }
        public static bool MouseButtonDown(int b) { var c = Button(b); return c != null && c.wasPressedThisFrame; }

        public static IReadOnlyList<TouchPoint> Touches
        {
            get
            {
                if (_touchFrame == Time.frameCount) return _touches;
                _touchFrame = Time.frameCount;
                _touches.Clear();
                var ts = Touchscreen.current;
                if (ts == null) return _touches;
                foreach (var t in ts.touches)
                {
                    bool pressed = t.press.isPressed;
                    bool began = t.press.wasPressedThisFrame;
                    bool ended = t.press.wasReleasedThisFrame;
                    if (!pressed && !ended) continue;
                    _touches.Add(new TouchPoint
                    {
                        Id = t.touchId.ReadValue(), Position = t.position.ReadValue(), Delta = t.delta.ReadValue(),
                        Began = began, Ended = ended,
                    });
                }
                return _touches;
            }
        }
#else
        private static KeyCode Map(KeyId k)
        {
            switch (k)
            {
                case KeyId.W: return KeyCode.W; case KeyId.A: return KeyCode.A; case KeyId.S: return KeyCode.S; case KeyId.D: return KeyCode.D;
                case KeyId.Q: return KeyCode.Q; case KeyId.E: return KeyCode.E; case KeyId.R: return KeyCode.R; case KeyId.F: return KeyCode.F;
                case KeyId.T: return KeyCode.T; case KeyId.V: return KeyCode.V; case KeyId.C: return KeyCode.C; case KeyId.X: return KeyCode.X;
                case KeyId.Z: return KeyCode.Z; case KeyId.G: return KeyCode.G; case KeyId.H: return KeyCode.H; case KeyId.M: return KeyCode.M;
                case KeyId.B: return KeyCode.B;
                case KeyId.Space: return KeyCode.Space; case KeyId.LeftShift: return KeyCode.LeftShift; case KeyId.LeftCtrl: return KeyCode.LeftControl;
                case KeyId.Tab: return KeyCode.Tab; case KeyId.Escape: return KeyCode.Escape; case KeyId.Enter: return KeyCode.Return;
                case KeyId.Alpha1: return KeyCode.Alpha1; case KeyId.Alpha2: return KeyCode.Alpha2; case KeyId.Alpha3: return KeyCode.Alpha3; case KeyId.Alpha4: return KeyCode.Alpha4;
                case KeyId.Up: return KeyCode.UpArrow; case KeyId.Down: return KeyCode.DownArrow; case KeyId.Left: return KeyCode.LeftArrow; case KeyId.Right: return KeyCode.RightArrow;
            }
            return KeyCode.None;
        }

        public static bool Key(KeyId k) => Input.GetKey(Map(k));
        public static bool KeyDown(KeyId k) => Input.GetKeyDown(Map(k));
        public static Vector2 MousePosition => Input.mousePosition;
        // Legacy "Mouse X/Y" axes are pixel deltas scaled by 0.1 in the default Input Manager.
        public static Vector2 MouseDelta => new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * 10f;
        public static float Scroll => Input.mouseScrollDelta.y;
        public static bool HasMouse => Input.mousePresent;
        public static bool MouseButton(int b) => Input.GetMouseButton(b);
        public static bool MouseButtonDown(int b) => Input.GetMouseButtonDown(b);

        public static IReadOnlyList<TouchPoint> Touches
        {
            get
            {
                if (_touchFrame == Time.frameCount) return _touches;
                _touchFrame = Time.frameCount;
                _touches.Clear();
                for (int i = 0; i < Input.touchCount; i++)
                {
                    var t = Input.GetTouch(i);
                    _touches.Add(new TouchPoint
                    {
                        Id = t.fingerId, Position = t.position, Delta = t.deltaPosition,
                        Began = t.phase == TouchPhase.Began,
                        Ended = t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled,
                    });
                }
                return _touches;
            }
        }
#endif

        /// <summary>True on phones/tablets or once any touch has been seen (touch laptops, mobile browsers).</summary>
        public static bool TouchMode
        {
            get
            {
                if (Application.isMobilePlatform) return true;
                if (Touches.Count > 0) _sawTouch = true;
                return _sawTouch;
            }
        }
        private static bool _sawTouch;
    }
}
