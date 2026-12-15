using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// Tiny input shim so the project works with either the new Input System or the legacy Input Manager.
public static class In
{
    /// True while you type in the command box, so letters don't also fire the demo's hotkeys or walk you around.
    public static bool Blocked;

    public static bool Down(KeyCode k) => !Blocked && RawDown(k);
    public static bool Held(KeyCode k) => !Blocked && RawHeld(k);

#if ENABLE_INPUT_SYSTEM
    static Key Map(KeyCode k)
    {
        if (k >= KeyCode.A && k <= KeyCode.Z) return Key.A + (k - KeyCode.A);
        switch (k)
        {
            case KeyCode.Tab: return Key.Tab;
            case KeyCode.Space: return Key.Space;
            case KeyCode.Escape: return Key.Escape;
            case KeyCode.LeftShift: return Key.LeftShift;
            case KeyCode.F8: return Key.F8;
        }
        return Key.None;
    }

    static bool RawDown(KeyCode k)
    {
        var kb = Keyboard.current; if (kb == null) return false;
        var key = Map(k); return key != Key.None && kb[key].wasPressedThisFrame;
    }

    static bool RawHeld(KeyCode k)
    {
        var kb = Keyboard.current; if (kb == null) return false;
        var key = Map(k); return key != Key.None && kb[key].isPressed;
    }

    public static bool MouseHeld(int button)
    {
        var m = Mouse.current; if (m == null) return false;
        return button == 0 ? m.leftButton.isPressed : button == 1 ? m.rightButton.isPressed : m.middleButton.isPressed;
    }

    public static Vector2 MouseDelta()
    {
        var m = Mouse.current; return m == null ? Vector2.zero : m.delta.ReadValue();
    }
#else
    static bool RawDown(KeyCode k) => Input.GetKeyDown(k);
    static bool RawHeld(KeyCode k) => Input.GetKey(k);
    public static bool MouseHeld(int button) => Input.GetMouseButton(button);
    public static Vector2 MouseDelta() => new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y")) * 10f;
#endif

    public static Vector2 Move()
    {
        float x = (Held(KeyCode.D) ? 1 : 0) - (Held(KeyCode.A) ? 1 : 0);
        float y = (Held(KeyCode.W) ? 1 : 0) - (Held(KeyCode.S) ? 1 : 0);
        return Vector2.ClampMagnitude(new Vector2(x, y), 1f);
    }
}
