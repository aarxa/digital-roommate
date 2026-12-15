// AI USAGE: Written with assistance from Claude (Anthropic, Claude Code).
// The team reviewed, tested and can explain this file.

using UnityEngine;

namespace LookAtThat
{
    public enum ArmMode { Rest, Point, Reach }

    /// <summary>
    /// Drives one arm's Two Bone IK constraint (upper arm -> forearm -> hand) by moving its
    /// goal (ikTarget) and elbow hint (ikHint).
    ///   Reach: the fingertips land on the closest SURFACE point of the object (shoulder's line of sight).
    ///          If that is farther than the arm can go, the arm extends fully toward it (OutOfReach).
    ///   Point: the arm extends toward the object's centre and the hand/index finger align with that ray.
    ///   Rest : the goal returns to the hand's bind pose (relaxed, arms down).
    /// The goal is re-computed every frame from the live object position, so dragging an object
    /// makes the hand follow it in real time.
    /// </summary>
    public class ArmController : MonoBehaviour
    {
        public HandSide side = HandSide.Right;

        [Header("Bones")]
        public Transform character;
        public Transform upperArm;
        public Transform lowerArm;
        public Transform hand;
        [Tooltip("On the hand's forward axis at the finger tips.")]
        public Transform fingertip;

        [Header("Two Bone IK goal objects (moved here, read by the constraint)")]
        public Transform ikTarget;
        public Transform ikHint;

        [Header("Visual: finger block that curls into a fist while pointing")]
        public Transform fingersBlock;

        [Header("Motion")]
        public float moveTime = 0.2f;
        [Range(0.9f, 1f)] public float maxExtension = 0.985f;

        public ArmMode Mode { get; private set; } = ArmMode.Rest;
        public SceneTarget Target { get; private set; }
        public bool OutOfReach { get; private set; }
        public float ArmLength => upperLen + lowerLen;
        public float HandLength => handLen;

        float upperLen, lowerLen, handLen;
        Vector3 restPos, restHint;   // character space
        Quaternion restRot;          // character space
        Vector3 posVel, hintVel, desiredPos;
        float curl, curlVel;
        Vector3 fingersScale0, fingersPos0;

        float SideSign => side == HandSide.Left ? -1f : 1f;

        void Start()
        {
            upperLen = Vector3.Distance(upperArm.position, lowerArm.position);
            lowerLen = Vector3.Distance(lowerArm.position, hand.position);
            handLen = Vector3.Distance(hand.position, fingertip.position);
            restPos = character.InverseTransformPoint(hand.position);
            restRot = Quaternion.Inverse(character.rotation) * hand.rotation;
            restHint = character.InverseTransformPoint(lowerArm.position) + new Vector3(SideSign * 0.06f, 0f, -0.3f);
            ikTarget.SetPositionAndRotation(hand.position, hand.rotation);
            ikHint.position = character.TransformPoint(restHint);
            desiredPos = ikTarget.position;
            if (fingersBlock)
            {
                fingersScale0 = fingersBlock.localScale;
                fingersPos0 = fingersBlock.localPosition;
            }
        }

        public void PointAt(SceneTarget t) { Mode = ArmMode.Point; Target = t; }
        public void ReachFor(SceneTarget t) { Mode = ArmMode.Reach; Target = t; }
        public void Rest() { Mode = ArmMode.Rest; Target = null; OutOfReach = false; }

        void Update()
        {
            if (Mode != ArmMode.Rest && Target == null) Rest();

            Vector3 shoulder = upperArm.position;
            float maxReach = ArmLength * maxExtension;
            Quaternion desiredRot;
            Vector3 desiredHint;

            if (Mode == ArmMode.Rest)
            {
                desiredPos = character.TransformPoint(restPos);
                desiredRot = character.rotation * restRot;
                desiredHint = character.TransformPoint(restHint);
            }
            else
            {
                Vector3 aim = Mode == ArmMode.Point ? Target.Center : Target.ClosestPoint(shoulder);
                Vector3 d = aim - shoulder;
                float dist = Mathf.Max(d.magnitude, 1e-3f);
                Vector3 dir = d / dist;

                if (Mode == ArmMode.Point)
                {
                    desiredPos = shoulder + dir * maxReach;
                    OutOfReach = false;
                }
                else
                {
                    float wrist = dist - handLen; // place the wrist so the finger tips touch the surface
                    OutOfReach = wrist > maxReach;
                    desiredPos = shoulder + dir * Mathf.Clamp(wrist, 0.12f, maxReach);
                }
                desiredRot = HandRotation(dir);
                // elbow hint: beside, below and slightly behind the middle of the arm
                desiredHint = (shoulder + desiredPos) * 0.5f + character.rotation * new Vector3(SideSign * 0.28f, -0.32f, -0.18f);
            }

            float dt = Time.deltaTime;
            ikTarget.position = Vector3.SmoothDamp(ikTarget.position, desiredPos, ref posVel, moveTime, Mathf.Infinity, dt);
            ikTarget.rotation = Quaternion.Slerp(ikTarget.rotation, desiredRot, 1f - Mathf.Exp(-dt / (moveTime * 0.5f)));
            ikHint.position = Vector3.SmoothDamp(ikHint.position, desiredHint, ref hintVel, moveTime, Mathf.Infinity, dt);

            // curl the three-finger block into a fist while pointing (index finger stays extended)
            curl = Mathf.SmoothDamp(curl, Mode == ArmMode.Point ? 1f : 0f, ref curlVel, 0.1f, Mathf.Infinity, dt);
            if (fingersBlock)
            {
                float k = Mathf.Lerp(1f, 0.3f, curl);
                fingersBlock.localScale = new Vector3(fingersScale0.x, fingersScale0.y, fingersScale0.z * k);
                fingersBlock.localPosition = fingersPos0 - new Vector3(0f, 0f, fingersScale0.z * (1f - k) * 0.5f);
            }
        }

        Quaternion HandRotation(Vector3 dir)
        {
            Vector3 up = Mathf.Abs(Vector3.Dot(dir, Vector3.up)) > 0.95f ? character.forward : Vector3.up;
            return Quaternion.LookRotation(dir, up); // fingers along the ray, thumb up
        }

        /// <summary>The IK goal has arrived at its desired pose (used for settle-time measurement).</summary>
        public bool Converged => (ikTarget.position - desiredPos).sqrMagnitude < 9e-6f && posVel.sqrMagnitude < 4e-4f; // 3 mm, 2 cm/s

        /// <summary>Reach accuracy: finger tip to the object's surface, in centimetres.</summary>
        public float ReachErrorCm
        {
            get
            {
                if (Mode != ArmMode.Reach || Target == null) return float.NaN;
                Vector3 tip = fingertip.position;
                return Vector3.Distance(tip, Target.ClosestPoint(tip)) * 100f;
            }
        }

        /// <summary>Pointing accuracy: angle between the finger ray and the ray hand -> object centre.</summary>
        public float PointErrorDegrees
        {
            get
            {
                if (Mode != ArmMode.Point || Target == null) return float.NaN;
                return Vector3.Angle(hand.forward, Target.Center - hand.position);
            }
        }
    }
}
