// AI USAGE: Written with assistance from Claude (Anthropic, Claude Code).
// The team reviewed, tested and can explain this file.

namespace LookAtThat
{
    public struct TestCase
    {
        public string Id;
        public string Category;
        public string Text;
        public ActionCommand[] Expected;
    }

    /// <summary>
    /// The 30-command evaluation set from the proposal (~20-30 commands incl. paraphrases and
    /// ambiguous references). Ground truth follows the scene layout built by the scene builder:
    ///   closest / in front -> yellow cylinder, highest -> purple cone, farthest -> orange torus,
    ///   leftmost -> green pyramid, behind the right shoulder -> cyan capsule.
    /// The same set will be run with the cloud LLM parser for the final comparison.
    /// </summary>
    public static class CommandTestSet
    {
        public const string Canonical = "canonical", Paraphrase = "paraphrase", Ambiguous = "ambiguous/spatial";

        static ActionCommand L(string t) => new ActionCommand(ActionType.Look, t);
        static ActionCommand P(string t) => new ActionCommand(ActionType.Point, t);
        static ActionCommand R(string t) => new ActionCommand(ActionType.Reach, t);
        static TestCase C(string id, string cat, string text, params ActionCommand[] exp)
            => new TestCase { Id = id, Category = cat, Text = text, Expected = exp };

        public static readonly TestCase[] Cases =
        {
            // canonical phrasing: verb + colour + shape
            C("C01", Canonical, "look at the red sphere", L("red_sphere")),
            C("C02", Canonical, "point at the blue cube", P("blue_cube")),
            C("C03", Canonical, "reach for the yellow cylinder", R("yellow_cylinder")),
            C("C04", Canonical, "look at the purple cone", L("purple_cone")),
            C("C05", Canonical, "point at the orange torus", P("orange_torus")),
            C("C06", Canonical, "look at the green pyramid", L("green_pyramid")),
            C("C07", Canonical, "point at the cyan capsule", P("cyan_capsule")),
            C("C08", Canonical, "reach for the red sphere", R("red_sphere")),
            C("C09", Canonical, "reach for the blue cube", R("blue_cube")),
            C("C10", Canonical, "point at the purple cone", P("purple_cone")),

            // paraphrases and synonyms
            C("P01", Paraphrase, "glance at the green pyramid", L("green_pyramid")),
            C("P02", Paraphrase, "take a peek at the orange torus", L("orange_torus")),
            C("P03", Paraphrase, "show me the purple cone", P("purple_cone")),
            C("P04", Paraphrase, "touch the red ball", R("red_sphere")),
            C("P05", Paraphrase, "eyes on the blue box", L("blue_cube")),
            C("P06", Paraphrase, "turn your head toward the cyan pill", L("cyan_capsule")),
            C("P07", Paraphrase, "gesture toward the yellow can", P("yellow_cylinder")),
            C("P08", Paraphrase, "stare at the cone", L("purple_cone")),
            C("P09", Paraphrase, "grab the sphere", R("red_sphere")),
            C("P10", Paraphrase, "check out the donut", L("orange_torus")),

            // ambiguous, spatial and compound references
            C("A01", Ambiguous, "look at the thing on your left", L("green_pyramid")),
            C("A02", Ambiguous, "point to the closest object", P("yellow_cylinder")),
            C("A03", Ambiguous, "reach for whatever is in front of you", R("yellow_cylinder")),
            C("A04", Ambiguous, "look at the ball", L("red_sphere")),
            C("A05", Ambiguous, "point at the highest object", P("purple_cone")),
            C("A06", Ambiguous, "look at the ring on the floor", L("orange_torus")),
            C("A07", Ambiguous, "point at the object farthest away", P("orange_torus")),
            C("A08", Ambiguous, "look at the thing behind your right shoulder", L("cyan_capsule")),
            C("A09", Ambiguous, "reach for the red one", R("red_sphere")),
            C("A10", Ambiguous, "look at the blue one then point at the red one", L("blue_cube"), P("red_sphere")),
        };
    }
}
