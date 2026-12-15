// AI USAGE: Written with assistance from Claude (Anthropic, Claude Code).
// The team reviewed, tested and can explain this file.

using UnityEngine;
using UnityEngine.Rendering;

namespace LookAtThat
{
    /// <summary>
    /// Draws the ACTUAL gaze ray (from the eyes, along where they point) and pointing rays (along the
    /// hand's forward axis). If a ray passes through its object, the pose is accurate. Toggle with F3.
    /// Runs in LateUpdate, after the Animator has applied the rig for this frame.
    /// </summary>
    public class DebugRays : MonoBehaviour
    {
        public GazeController gaze;
        public ArmController leftArm;
        public ArmController rightArm;
        public Material lineMaterial;
        public bool show = true;

        LineRenderer gazeLine, leftLine, rightLine;

        void Start()
        {
            gazeLine = Make("GazeRay", new Color(0.45f, 0.8f, 1f, 0.9f));
            leftLine = Make("LeftPointRay", new Color(1f, 0.66f, 0.3f, 0.9f));
            rightLine = Make("RightPointRay", new Color(1f, 0.66f, 0.3f, 0.9f));
        }

        LineRenderer Make(string n, Color c)
        {
            var go = new GameObject(n);
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = lineMaterial;
            lr.positionCount = 2;
            lr.useWorldSpace = true;
            lr.startWidth = 0.009f;
            lr.endWidth = 0.004f;
            lr.startColor = c;
            lr.endColor = new Color(c.r, c.g, c.b, 0.2f);
            lr.numCapVertices = 2;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.enabled = false;
            return lr;
        }

        void LateUpdate()
        {
            bool g = show && gaze.Focus != null;
            gazeLine.enabled = g;
            if (g)
            {
                Vector3 o = gaze.EyeCenter;
                float len = Vector3.Distance(o, gaze.Focus.Center);
                gazeLine.SetPosition(0, o);
                gazeLine.SetPosition(1, o + gaze.GazeDirection * len);
            }
            Arm(leftArm, leftLine);
            Arm(rightArm, rightLine);
        }

        void Arm(ArmController a, LineRenderer lr)
        {
            bool on = show && a.Mode == ArmMode.Point && a.Target != null;
            lr.enabled = on;
            if (!on) return;
            Vector3 o = a.fingertip.position;
            float len = Vector3.Distance(o, a.Target.Center);
            lr.SetPosition(0, o);
            lr.SetPosition(1, o + a.hand.forward * len);
        }
    }
}
