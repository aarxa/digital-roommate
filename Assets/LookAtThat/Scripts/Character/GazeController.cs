// AI USAGE: Written with assistance from Claude (Anthropic, Claude Code).
// The team reviewed, tested and can explain this file.

using UnityEngine;

namespace LookAtThat
{
    /// <summary>
    /// Drives the gaze rig. Unity Animation Rigging Multi-Aim constraints (chest -> neck -> head -> eyes,
    /// each with a joint limit) aim at three goal objects that THIS script moves:
    ///   eyeTarget  (fast)   - the eyes lead,
    ///   headTarget (medium) - the head and neck follow,
    ///   bodyTarget (slow)   - the torso turns last,
    /// which is roughly how people re-orient toward something.
    /// Goals are smoothed in spherical coordinates around the head, so the gaze sweeps around the
    /// body instead of cutting through it when switching between targets on opposite sides.
    /// </summary>
    public class GazeController : MonoBehaviour
    {
        [Header("Multi-Aim goal objects (moved here, read by the constraints)")]
        public Transform eyeTarget;
        public Transform headTarget;
        public Transform bodyTarget;

        [Header("Bones (read only, for metrics)")]
        public Transform character;
        public Transform head;
        public Transform leftEye;
        public Transform rightEye;

        [Header("Re-orientation time constants (s)")]
        public float eyeTime = 0.045f;
        public float headTime = 0.16f;
        public float bodyTime = 0.32f;

        [Header("Idle gaze point (character space)")]
        public Vector3 restPoint = new Vector3(0f, 1.6f, 2.5f);

        [Header("Blink (visual only, eye meshes)")]
        public bool blinkEnabled = true;
        public Transform leftEyeVisual;
        public Transform rightEyeVisual;

        public SceneTarget Focus { get; private set; }

        readonly Follower eyeF = new Follower(), headF = new Follower(), bodyF = new Follower();
        float nextBlink = 2.5f, blinkStart = -10f;
        Vector3 baseScaleL, baseScaleR;

        public void LookAt(SceneTarget t) { Focus = t; }
        public void ResetGaze() { Focus = null; }

        Vector3 Origin => character.TransformPoint(new Vector3(0f, 1.6f, 0f));
        public Vector3 DesiredPoint => Focus != null ? Focus.Center : character.TransformPoint(restPoint);

        void Start()
        {
            Vector3 o = Origin, p = DesiredPoint;
            eyeF.Snap(o, p);
            headF.Snap(o, p);
            bodyF.Snap(o, p);
            Apply(o);
            if (leftEyeVisual) baseScaleL = leftEyeVisual.localScale;
            if (rightEyeVisual) baseScaleR = rightEyeVisual.localScale;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            Vector3 o = Origin, p = DesiredPoint;
            eyeF.Step(o, p, eyeTime, dt);
            headF.Step(o, p, headTime, dt);
            bodyF.Step(o, p, bodyTime, dt);
            Apply(o);
            Blink();
        }

        void Apply(Vector3 o)
        {
            eyeTarget.position = eyeF.Point(o);
            headTarget.position = headF.Point(o);
            bodyTarget.position = bodyF.Point(o);
        }

        /// <summary>Eyes and head goals have arrived (used for settle-time measurement).</summary>
        public bool Converged => eyeF.Settled && headF.Settled;

        public Vector3 EyeCenter => (leftEye.position + rightEye.position) * 0.5f;
        public Vector3 GazeDirection => (leftEye.forward + rightEye.forward).normalized;

        /// <summary>Angle (deg) between where the eyes actually point and the focus object's centre.</summary>
        public float GazeErrorDegrees => Focus == null ? float.NaN : Vector3.Angle(GazeDirection, Focus.Center - EyeCenter);

        /// <summary>Angle (deg) between the head's forward axis and the focus object.</summary>
        public float HeadErrorDegrees => Focus == null ? float.NaN : Vector3.Angle(head.forward, Focus.Center - head.position);

        void Blink()
        {
            if (!leftEyeVisual || !rightEyeVisual) return;
            float t = Time.time;
            if (blinkEnabled && t > nextBlink)
            {
                blinkStart = t;
                nextBlink = t + Random.Range(2.5f, 5.5f);
            }
            float k = (t - blinkStart) / 0.14f;
            float squash = (k >= 0f && k <= 1f) ? 1f - 0.9f * Mathf.Sin(k * Mathf.PI) : 1f;
            leftEyeVisual.localScale = new Vector3(baseScaleL.x, baseScaleL.y * squash, baseScaleL.z);
            rightEyeVisual.localScale = new Vector3(baseScaleR.x, baseScaleR.y * squash, baseScaleR.z);
        }

        /// <summary>
        /// Smooths a goal point as (direction, distance) around an origin. The angle to the wanted
        /// direction and the distance are each driven by a critically damped spring (SmoothDamp).
        /// </summary>
        class Follower
        {
            Vector3 dir = Vector3.forward;
            float dist = 2f, angVel, distVel;
            int closeFrames;
            public bool Settled { get; private set; }

            public void Snap(Vector3 origin, Vector3 point)
            {
                Vector3 d = point - origin;
                dist = Mathf.Max(d.magnitude, 0.05f);
                dir = d / dist;
                angVel = distVel = 0f;
                closeFrames = 3;
                Settled = true;
            }

            public void Step(Vector3 origin, Vector3 point, float time, float dt)
            {
                Vector3 d = point - origin;
                float m = Mathf.Max(d.magnitude, 0.05f);
                Vector3 want = d / m;
                float angle = Vector3.Angle(dir, want);
                float next = Mathf.SmoothDamp(angle, 0f, ref angVel, time, Mathf.Infinity, dt);
                dir = Vector3.RotateTowards(dir, want, Mathf.Max(0f, angle - next) * Mathf.Deg2Rad, 0f).normalized;
                dist = Mathf.SmoothDamp(dist, m, ref distVel, time, Mathf.Infinity, dt);
                // Settled = within 0.3 deg and 1 cm of the goal for 3 frames in a row. No velocity test:
                // near 0 deg, float noise in Vector3.Angle makes SmoothDamp's velocity flicker above any
                // small threshold, which used to leave the settle timer stuck on "moving (gaze)".
                bool close = next < 0.3f && Mathf.Abs(dist - m) < 0.01f;
                closeFrames = close ? closeFrames + 1 : 0;
                Settled = closeFrames >= 3;
            }

            public Vector3 Point(Vector3 origin) => origin + dir * dist;
        }
    }
}
