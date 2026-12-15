// AI USAGE: Written with assistance from Claude (Anthropic, Claude Code).
// The team reviewed, tested and can explain this file.

using UnityEngine;

namespace LookAtThat
{
    /// <summary>
    /// Left-drag any target to move it in the plane facing the camera. Because gaze and arm goals
    /// are recomputed from the live object position each frame, the avatar re-targets while you drag.
    /// </summary>
    public class ObjectDragger : MonoBehaviour
    {
        public Camera cam;

        public SceneTarget Hovered { get; private set; }
        public SceneTarget Dragging { get; private set; }

        Plane plane;
        Vector3 offset;

        void Update()
        {
            if (cam == null) cam = Camera.main;
            if (cam == null) return;
            Ray ray = cam.ScreenPointToRay(Input.mousePosition);

            Hovered = null;
            if (Dragging == null && !CommandConsole.PointerOverUI && Physics.Raycast(ray, out RaycastHit hit, 60f))
                Hovered = hit.collider.GetComponentInParent<SceneTarget>();

            if (Input.GetMouseButtonDown(0) && Hovered != null)
            {
                Dragging = Hovered;
                TargetMover mover = Dragging.GetComponent<TargetMover>();
                if (mover) mover.moving = false;
                plane = new Plane(-cam.transform.forward, Dragging.transform.position);
                offset = plane.Raycast(ray, out float enter) ? Dragging.transform.position - ray.GetPoint(enter) : Vector3.zero;
            }

            if (Dragging == null) return;
            if (!Input.GetMouseButton(0)) { Dragging = null; return; }
            if (plane.Raycast(ray, out float e))
            {
                Vector3 p = ray.GetPoint(e) + offset;
                p.y = Mathf.Max(p.y, 0.05f);
                Dragging.transform.position = p;
                Physics.SyncTransforms();
            }
        }
    }
}
