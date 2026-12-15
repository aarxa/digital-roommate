using System.Collections.Generic;
using UnityEngine;

/// The shared look of the on-screen panels (IMGUI): colours, fonts, rounded backgrounds and buttons.
public static class HudStyle
{
    public static readonly Color Accent = Hex("#38bdf8");
    public static readonly Color Ink = new Color(0.92f, 0.95f, 0.98f);
    public static readonly Color Muted = new Color(0.60f, 0.67f, 0.76f);
    public static readonly Color Good = Hex("#7ee787");
    public static readonly Color Bad = Hex("#ff7b72");
    public static readonly Color Warn = Hex("#f6b26b");
    public static readonly Color PanelBg = new Color(0.035f, 0.06f, 0.10f, 0.94f);
    public static readonly Color Dark = new Color(0.06f, 0.08f, 0.11f);

    public const string AccentHex = "#38bdf8", MutedHex = "#8fa1bc", GoodHex = "#7ee787", BadHex = "#ff7b72", WarnHex = "#f6b26b";

    /// Same scale rule for every panel: 1.0 at 1500×900, never below 0.6.
    public static float Scale => Mathf.Clamp(Mathf.Min(Screen.height / 900f, Screen.width / 1500f), 0.6f, 2f);

    static Font _ui, _mono;
    public static Font UI => _ui ? _ui : (_ui = OsFont("Helvetica Neue", "Segoe UI", "Arial"));
    public static Font Mono => _mono ? _mono : (_mono = OsFont("Menlo", "Consolas", "Courier New"));

    /// A dynamic OS font from the names this machine has, in order. Asking Unity for a family that isn't installed
    /// (Helvetica Neue and Menlo on Windows) makes it log "Unable to find a font file" every time it draws text,
    /// thousands of lines a second, so missing names are left out. If none of them is found, ask for all of them.
    static Font OsFont(params string[] names)
    {
        var installed = Font.GetOSInstalledFontNames();
        var have = new List<string>();
        foreach (var n in names)
            foreach (var i in installed)
                if (i.StartsWith(n, System.StringComparison.OrdinalIgnoreCase)) { have.Add(n); break; }
        var f = Font.CreateDynamicFontFromOSFont(have.Count > 0 ? have.ToArray() : names, 14);
        f.hideFlags = HideFlags.HideAndDontSave;
        return f;
    }

    public static Color Hex(string hex) { ColorUtility.TryParseHtmlString(hex, out var c); return c; }

    // ------------------------------------------------------------------ textures
    static readonly Dictionary<string, Texture2D> _cache = new Dictionary<string, Texture2D>();

    /// A rounded rectangle for 9-slicing: use it with style.border = Border(radius).
    public static Texture2D Rounded(Color fill, int radius, Color? edge = null, int edgePx = 0)
    {
        string key = $"r{fill}{radius}{edge}{edgePx}";
        if (_cache.TryGetValue(key, out var hit) && hit) return hit;
        int n = radius * 2 + 2;
        var t = NewTex(n, n);
        var px = new Color[n * n];
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float cx = Mathf.Clamp(x + 0.5f, radius, n - radius), cy = Mathf.Clamp(y + 0.5f, radius, n - radius);
            float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
            float a = Mathf.Clamp01(radius - d + 0.5f);
            var c = edge.HasValue && d > radius - edgePx ? edge.Value : fill;
            c.a *= a;
            px[y * n + x] = c;
        }
        t.SetPixels(px); t.Apply();
        return _cache[key] = t;
    }

    /// A small triangle pointing down, for speech bubbles and the cup's label.
    public static Texture2D Tail(Color fill)
    {
        string key = $"t{fill}";
        if (_cache.TryGetValue(key, out var hit) && hit) return hit;
        const int w = 18, h = 10;
        var t = NewTex(w, h);
        var px = new Color[w * h];
        for (int y = 0; y < h; y++)       // y = 0 is the bottom row (the tip)
        for (int x = 0; x < w; x++)
        {
            float half = (y + 0.5f) / h * (w * 0.5f);
            float a = Mathf.Clamp01(half - Mathf.Abs(x + 0.5f - w * 0.5f) + 0.5f);
            var c = fill; c.a *= a;
            px[y * w + x] = c;
        }
        t.SetPixels(px); t.Apply();
        return _cache[key] = t;
    }

    static Texture2D NewTex(int w, int h) => new Texture2D(w, h, TextureFormat.RGBA32, false)
    {
        wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave,
    };

    public static RectOffset Border(int r) => new RectOffset(r, r, r, r);

    // ------------------------------------------------------------------ styles
    public static GUIStyle Panel(int radius = 10, Color? bg = null) => new GUIStyle
    {
        normal = { background = Rounded(bg ?? PanelBg, radius) },
        border = Border(radius),
        padding = new RectOffset(14, 14, 12, 12),
    };

    public static GUIStyle Text(int size, Color color, FontStyle style = FontStyle.Normal, bool wrap = true, Font font = null) => new GUIStyle
    {
        font = font ? font : UI, fontSize = size, fontStyle = style, wordWrap = wrap, richText = true,
        normal = { textColor = color }, clipping = TextClipping.Overflow,
        padding = new RectOffset(0, 0, 1, 1), margin = new RectOffset(0, 0, 2, 2),
    };

    /// A flat, rounded button: dark blue-grey, lighter on hover, accent while pressed.
    public static GUIStyle Button()
    {
        var s = new GUIStyle
        {
            font = UI, fontSize = 13, alignment = TextAnchor.MiddleCenter, richText = true,
            border = Border(6), padding = new RectOffset(10, 10, 4, 4), margin = new RectOffset(0, 0, 3, 3),
            fixedHeight = 28, stretchWidth = true, clipping = TextClipping.Clip,
        };
        s.normal.background = Rounded(new Color(0.13f, 0.19f, 0.27f, 0.95f), 6);
        s.hover.background = Rounded(new Color(0.18f, 0.27f, 0.38f, 0.98f), 6);
        s.active.background = Rounded(new Color(0.12f, 0.45f, 0.62f, 1f), 6);
        s.normal.textColor = s.hover.textColor = Ink;
        s.active.textColor = Color.white;
        return s;
    }
}
