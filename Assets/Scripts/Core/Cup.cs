using UnityEngine;

/// The one interactive object of the midpoint prototype. Pivot is at the cup's base.
public class Cup : MonoBehaviour
{
    public string id = "cup";
    public bool dirty;
    public Renderer topRenderer, markerRenderer;
    public Material cleanTop, dirtyTop, cleanMarker, dirtyMarker;
    public Transform marker;

    public RoommateBody HeldBy { get; private set; }
    public Vector3 Center => transform.position + Vector3.up * 0.06f;
    public string ActualLocation => HeldBy != null ? "hand" : Anchor.Locate(transform.position);
    public string StatusString => dirty ? "dirty" : "clean";

    public void SetDirty(bool d)
    {
        dirty = d;
        if (topRenderer) topRenderer.sharedMaterial = d ? dirtyTop : cleanTop;
        if (markerRenderer) markerRenderer.sharedMaterial = d ? dirtyMarker : cleanMarker;
    }

    public void AttachTo(RoommateBody body)
    {
        HeldBy = body;
        transform.SetParent(body.hand, false);
        transform.localPosition = new Vector3(0f, -0.05f, 0.05f);
        transform.localRotation = Quaternion.identity;
    }

    public void PlaceAt(Vector3 surfacePoint)
    {
        HeldBy = null;
        transform.SetParent(null, true);
        transform.position = surfacePoint;
        transform.rotation = Quaternion.identity;
    }

    void Start() { SetDirty(dirty); }

    void Update()
    {
        if (marker) marker.localPosition = new Vector3(0, 0.45f + Mathf.Sin(Time.time * 3f) * 0.04f, 0);
        if (HeldBy == null) transform.rotation = Quaternion.identity;
    }
}
