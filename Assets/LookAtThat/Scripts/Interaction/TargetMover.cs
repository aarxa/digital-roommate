// AI USAGE: Written with assistance from Claude (Anthropic, Claude Code).
// The team reviewed, tested and can explain this file.

using UnityEngine;

namespace LookAtThat
{
    /// <summary>
    /// Hands-free re-targeting demo (F4): moves the object along a smooth figure-eight that starts
    /// at its current position and stays within arm's reach.
    /// </summary>
    public class TargetMover : MonoBehaviour
    {
        public bool moving;
        public Vector3 amplitude = new Vector3(0.28f, 0.16f, 0.12f);
        public float speed = 0.8f;

        Vector3 origin;
        float t;

        public void Toggle()
        {
            moving = !moving;
            if (moving) { origin = transform.position; t = 0f; }
        }

        void Update()
        {
            if (!moving) return;
            t += Time.deltaTime * speed;
            Vector3 offset = new Vector3(Mathf.Sin(t) * amplitude.x,
                                         Mathf.Sin(2f * t) * amplitude.y,
                                         (Mathf.Cos(t) - 1f) * amplitude.z);
            transform.position = origin + offset;
            Physics.SyncTransforms();
        }
    }
}
