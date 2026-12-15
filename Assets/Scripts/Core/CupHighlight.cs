using UnityEngine;

/// A pulsing ring around the cup, so it reads from the overhead camera. Hidden while the cup is carried
/// and in the capture tool's clean renders.
[RequireComponent(typeof(Cup))]
public class CupHighlight : MonoBehaviour
{
    public Color color = new Color(0.22f, 0.74f, 0.97f);
    public float radius = 0.15f;
    public float width = 0.024f;

    const int Segments = 56;
    Cup _cup;
    LineRenderer _ring, _ripple;
    Material _mat;

    void Awake()
    {
        _cup = GetComponent<Cup>();
        var shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Unlit/Color");
        _mat = new Material(shader) { name = "Cup Highlight" };
        _ring = Ring("Cup Highlight Ring", width);
        _ripple = Ring("Cup Highlight Ripple", width * 0.6f);
    }

    LineRenderer Ring(string name, float w)
    {
        var go = new GameObject(name);
        go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);   // ribbon lies flat (TransformZ faces down)
        var lr = go.AddComponent<LineRenderer>();
        lr.sharedMaterial = _mat;
        lr.loop = true; lr.useWorldSpace = true; lr.positionCount = Segments;
        lr.widthMultiplier = w;
        lr.alignment = LineAlignment.TransformZ;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.numCornerVertices = 0; lr.numCapVertices = 0;
        return lr;
    }

    void LateUpdate()
    {
        bool show = _cup.HeldBy == null && !DemoHUD.Suppress;
        _ring.enabled = _ripple.enabled = show;
        if (!show) return;

        var c = transform.position + Vector3.up * 0.008f;
        float t = Time.time;
        Draw(_ring, c, radius * (1f + 0.07f * Mathf.Sin(t * 3.2f)), 0.95f);
        float k = Mathf.Repeat(t * 0.7f, 1f);   // ripple: grows and fades once every ~1.4 s
        Draw(_ripple, c, radius * (1.1f + 0.9f * k), 0.7f * (1f - k));
    }

    void Draw(LineRenderer lr, Vector3 c, float r, float alpha)
    {
        for (int i = 0; i < Segments; i++)
        {
            float a = i * Mathf.PI * 2f / Segments;
            lr.SetPosition(i, c + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r));
        }
        var col = color; col.a = alpha;
        lr.startColor = lr.endColor = col;
    }

    void OnDestroy()
    {
        if (_ring) Destroy(_ring.gameObject);
        if (_ripple) Destroy(_ripple.gameObject);
        if (_mat) Destroy(_mat);
    }
}
