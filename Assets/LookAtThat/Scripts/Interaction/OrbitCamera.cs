// AI USAGE: Written with assistance from Claude (Anthropic, Claude Code).
// The team reviewed, tested and can explain this file.

using UnityEngine;

namespace LookAtThat
{
    /// <summary>Right-drag to orbit, scroll to zoom, middle-drag to pan. Smoothly damped.</summary>
    public class OrbitCamera : MonoBehaviour
    {
        public Vector3 pivot = new Vector3(0f, 1.05f, 0.5f);
        public float yaw = 195f;
        public float pitch = 12f;
        public float distance = 4.3f;
        public float minDistance = 0.6f, maxDistance = 10f;

        float tYaw, tPitch, tDist;
        Vector3 tPivot, lastMouse;
        Vector3 homePivot;
        float homeYaw, homePitch, homeDist;

        void Awake()
        {
            tYaw = yaw; tPitch = pitch; tDist = distance; tPivot = pivot;
            homePivot = pivot; homeYaw = yaw; homePitch = pitch; homeDist = distance;
            Apply();
        }

        public void SetView(Vector3 newPivot, float newYaw, float newPitch, float newDistance, bool snap)
        {
            tPivot = newPivot; tYaw = newYaw; tPitch = newPitch; tDist = newDistance;
            if (snap) { pivot = tPivot; yaw = tYaw; pitch = tPitch; distance = tDist; Apply(); }
        }

        public void ResetView(bool snap = false) => SetView(homePivot, homeYaw, homePitch, homeDist, snap);

        void LateUpdate()
        {
            Vector3 mouse = Input.mousePosition;
            Vector3 delta = mouse - lastMouse;
            lastMouse = mouse;

            if (Input.GetMouseButton(1))
            {
                tYaw += delta.x * 0.25f;
                tPitch = Mathf.Clamp(tPitch - delta.y * 0.2f, -15f, 75f);
            }
            if (Input.GetMouseButton(2))
            {
                float k = tDist * 0.0015f;
                tPivot -= transform.right * delta.x * k + transform.up * delta.y * k;
            }
            float scroll = Input.mouseScrollDelta.y;
            if (Mathf.Abs(scroll) > 0.01f && !CommandConsole.PointerOverUI)
                tDist = Mathf.Clamp(tDist * Mathf.Pow(0.9f, scroll), minDistance, maxDistance);

            float s = 1f - Mathf.Exp(-Time.unscaledDeltaTime * 10f);
            yaw = Mathf.LerpAngle(yaw, tYaw, s);
            pitch = Mathf.Lerp(pitch, tPitch, s);
            distance = Mathf.Lerp(distance, tDist, s);
            pivot = Vector3.Lerp(pivot, tPivot, s);
            Apply();
        }

        void Apply()
        {
            Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);
            transform.SetPositionAndRotation(pivot - rot * Vector3.forward * distance, rot);
        }
    }
}
