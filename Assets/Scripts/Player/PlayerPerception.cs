using UnityEngine;

/// Sets the record's "seen" flag when the cup is actually in your view (on screen, not occluded).
public class PlayerPerception : MonoBehaviour
{
    public Camera cam;
    public Cup cup;
    public float maxDistance = 14f;

    void Update()
    {
        var ws = WorldState.I;
        if (ws == null || !ws.PlayerHome || cup == null || !cam.isActiveAndEnabled) return;
        if (CanSee(cup)) ws.MarkSeen(cup.id);
    }

    public bool CanSee(Cup c)
    {
        var p = c.Center;
        var vp = cam.WorldToViewportPoint(p);
        if (vp.z <= 0f || vp.z > maxDistance || vp.x < 0f || vp.x > 1f || vp.y < 0f || vp.y > 1f) return false;
        if (Physics.Linecast(cam.transform.position, p, out var hit))
            return hit.collider.GetComponentInParent<Cup>() == c;
        return true;
    }
}
