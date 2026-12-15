// AI USAGE: Written with assistance from Claude (Anthropic, Claude Code).
// The team reviewed, tested and can explain this file.

using System.Text;
using UnityEngine;

namespace LookAtThat
{
    /// <summary>
    /// Executes parsed payloads: resolves each target id to a SceneTarget and dispatches to the
    /// gaze rig and the two arms.
    ///   look  -> gaze only (arms keep doing what they were doing)
    ///   point / reach -> the hand on the target's side (or the one asked for); the other arm rests;
    ///                    the eyes follow the hand unless the same command has its own "look"
    ///   reset -> everything back to rest
    /// Also measures settle time: seconds from command to the eyes, head and hands arriving.
    /// </summary>
    public class DigitalHumanController : MonoBehaviour
    {
        public Transform character;
        public GazeController gaze;
        public ArmController leftArm;
        public ArmController rightArm;

        public float LastCommandTime { get; private set; } = -1f;
        public float SettleTime { get; private set; } = float.NaN;
        public string LastStatus { get; private set; } = "idle";
        public bool Moving => LastCommandTime >= 0f && float.IsNaN(SettleTime);

        public void Execute(ParseResult result)
        {
            if (result == null) return;
            if (result.Commands.Count == 0)
            {
                LastStatus = result.Errors.Count > 0 ? "no action: " + result.Errors[0] : "no action";
                return;
            }

            var sb = new StringBuilder();
            foreach (ActionCommand c in result.Commands)
            {
                if (c.Action != ActionType.Reset) continue;
                gaze.ResetGaze();
                leftArm.Rest();
                rightArm.Rest();
                sb.Append("reset pose; ");
                break;
            }

            SceneTarget gazeTarget = null;
            bool explicitGaze = false, leftUsed = false, rightUsed = false, anyArm = false;
            foreach (ActionCommand c in result.Commands)
            {
                if (c.Action == ActionType.Reset) continue;
                SceneTarget t = SceneTarget.Find(c.Target);
                if (t == null)
                {
                    sb.Append("unknown target '").Append(c.Target).Append("'; ");
                    continue;
                }
                if (c.Action == ActionType.Look)
                {
                    gazeTarget = t;
                    explicitGaze = true;
                    sb.Append("eyes + head -> ").Append(t.DisplayName).Append("; ");
                    continue;
                }

                ArmController arm = ChooseArm(t, c.Hand, ref leftUsed, ref rightUsed);
                anyArm = true;
                if (c.Action == ActionType.Point) arm.PointAt(t); else arm.ReachFor(t);
                if (!explicitGaze && gazeTarget == null) gazeTarget = t;
                sb.Append(arm.side == HandSide.Left ? "left" : "right").Append(" hand -> ")
                  .Append(c.Action == ActionType.Point ? "point at " : "reach for ").Append(t.DisplayName).Append("; ");
            }

            if (anyArm)
            {
                if (!leftUsed) leftArm.Rest();
                if (!rightUsed) rightArm.Rest();
            }
            if (gazeTarget != null) gaze.LookAt(gazeTarget);

            LastCommandTime = Time.time;
            SettleTime = float.NaN;
            ResetTracking();
            LastStatus = sb.ToString().TrimEnd(' ', ';');
        }

        ArmController ChooseArm(SceneTarget t, HandSide preferred, ref bool leftUsed, ref bool rightUsed)
        {
            HandSide s = preferred;
            if (s == HandSide.Auto)
            {
                float x = character.InverseTransformPoint(t.Center).x; // +x = the avatar's right
                s = x >= 0f ? HandSide.Right : HandSide.Left;
                if (s == HandSide.Right && rightUsed && !leftUsed) s = HandSide.Left;
                else if (s == HandSide.Left && leftUsed && !rightUsed) s = HandSide.Right;
            }
            if (s == HandSide.Left) { leftUsed = true; return leftArm; }
            rightUsed = true;
            return rightArm;
        }

        /// <summary>Which effectors are still travelling (diagnostics for the HUD).</summary>
        public string MovingParts
        {
            get
            {
                var sb = new StringBuilder();
                if (!gaze.Converged) sb.Append("gaze ");
                if (!leftArm.Converged) sb.Append("L ");
                if (!rightArm.Converged) sb.Append("R ");
                return sb.Length == 0 ? "-" : sb.ToString().Trim();
            }
        }

        // time (since the command) at which each part last became converged, for diagnostics
        float gazeAt, leftAt, rightAt;
        bool gazeWas, leftWas, rightWas;
        int frames;

        void Track(bool now, ref bool was, ref float at)
        {
            if (now && !was) at = Time.time - LastCommandTime;
            was = now;
        }

        void LateUpdate()
        {
            if (!Moving) return;
            frames++;
            Track(gaze.Converged, ref gazeWas, ref gazeAt);
            Track(leftArm.Converged, ref leftWas, ref leftAt);
            Track(rightArm.Converged, ref rightWas, ref rightAt);
            if (Time.time - LastCommandTime > 0.05f && gazeWas && leftWas && rightWas)
            {
                SettleTime = Time.time - LastCommandTime;
                Debug.Log($"[Settle] {SettleTime:0.00}s (gaze {gazeAt:0.00}, L {leftAt:0.00}, R {rightAt:0.00}; {frames} frames)  {LastStatus}");
            }
        }

        void ResetTracking()
        {
            gazeWas = leftWas = rightWas = false;
            gazeAt = leftAt = rightAt = 0f;
            frames = 0;
        }
    }
}
