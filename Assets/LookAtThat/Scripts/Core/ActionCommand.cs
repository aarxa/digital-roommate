// AI USAGE: Written with assistance from Claude (Anthropic, Claude Code).
// The team reviewed, tested and can explain this file.

using System.Collections.Generic;
using System.Text;

namespace LookAtThat
{
    /// <summary>What the body should do. Matches the proposal payload: "look | point | reach" (+ reset).
    /// Digital Roommate merge: Find / Clean / Put / Bring are household tasks the roommate robot plans
    /// against its world state. They are appended so the original values keep their numbers.</summary>
    public enum ActionType { Look, Point, Reach, Reset, Find, Clean, Put, Bring }

    /// <summary>Which hand to use. Auto = the hand on the same side as the target.</summary>
    public enum HandSide { Auto, Left, Right }

    /// <summary>
    /// One atomic instruction produced by a parser. This is the JSON payload from the proposal:
    /// {"action": "look | point | reach", "target": "object_name"} (+ optional "hand").
    /// Kinematics only ever sees this struct, never the raw text, so parsers are swappable.
    /// </summary>
    public struct ActionCommand
    {
        public ActionType Action;
        public string Target;   // SceneTarget.id, e.g. "red_sphere" (null for Reset)
        public HandSide Hand;
        public string Destination; // Put / Bring only: where the target should end up, e.g. "sink" or "you"

        public ActionCommand(ActionType action, string target, HandSide hand = HandSide.Auto)
        {
            Action = action;
            Target = target;
            Hand = hand;
            Destination = null;
        }

        public ActionCommand(ActionType action, string target, string destination)
        {
            Action = action;
            Target = target;
            Hand = HandSide.Auto;
            Destination = destination;
        }

        public string ToJson()
        {
            var sb = new StringBuilder();
            sb.Append("{\"action\":\"").Append(Action.ToString().ToLowerInvariant()).Append('"');
            if (!string.IsNullOrEmpty(Target)) sb.Append(",\"target\":\"").Append(Target).Append('"');
            if (!string.IsNullOrEmpty(Destination)) sb.Append(",\"destination\":\"").Append(Destination).Append('"');
            if (Hand != HandSide.Auto) sb.Append(",\"hand\":\"").Append(Hand.ToString().ToLowerInvariant()).Append('"');
            sb.Append('}');
            return sb.ToString();
        }

        public override string ToString() => ToJson();
    }

    /// <summary>Everything a parser returns for one typed line.</summary>
    public class ParseResult
    {
        public string Input;
        public string ParserName;
        public readonly List<ActionCommand> Commands = new List<ActionCommand>();
        public readonly List<string> Errors = new List<string>();
        public double ParseMilliseconds;
        /// <summary>True when the LLM parser could not answer and the keyword parser was used instead.</summary>
        public bool UsedFallback;

        /// <summary>True when at least one command was produced and no clause failed.</summary>
        public bool Success => Commands.Count > 0 && Errors.Count == 0;

        public string ToJson()
        {
            if (Commands.Count == 0) return "{}";
            if (Commands.Count == 1) return Commands[0].ToJson();
            var sb = new StringBuilder("[");
            for (int i = 0; i < Commands.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(Commands[i].ToJson());
            }
            return sb.Append(']').ToString();
        }
    }
}
