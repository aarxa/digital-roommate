using LookAtThat;

/// Parse test set for the apartment, in the style of Look at That's CommandTestSet:
/// canonical phrasing, paraphrases, and ambiguous / context-dependent requests.
/// The keyword baseline is expected to miss most paraphrases and ambiguous lines (no synonyms,
/// no pronouns); the LLM parser should be scored on the same set for the final comparison.
public static class RoommateCommandTestSet
{
    public const string Canonical = "canonical", Paraphrase = "paraphrase", Ambiguous = "ambiguous/context";
    const string You = RoommateKeywordParser.PlayerId;

    static ActionCommand Do(ActionType a, string t) => new ActionCommand(a, t);
    static ActionCommand Move(ActionType a, string t, string dest) => new ActionCommand(a, t, dest);
    static TestCase C(string id, string cat, string text, params ActionCommand[] exp)
        => new TestCase { Id = id, Category = cat, Text = text, Expected = exp };

    public static readonly TestCase[] Cases =
    {
        C("RC01", Canonical, "where is my cup", Do(ActionType.Find, "cup")),
        C("RC02", Canonical, "point at the cup", Do(ActionType.Point, "cup")),
        C("RC03", Canonical, "look at the cup", Do(ActionType.Look, "cup")),
        C("RC04", Canonical, "reach for the cup", Do(ActionType.Reach, "cup")),
        C("RC05", Canonical, "put the cup in the sink", Move(ActionType.Put, "cup", "sink")),
        C("RC06", Canonical, "put the cup on the desk", Move(ActionType.Put, "cup", "desk")),
        C("RC07", Canonical, "move the cup to the coffee table", Move(ActionType.Put, "cup", "coffee_table")),
        C("RC08", Canonical, "bring me the cup", Move(ActionType.Bring, "cup", You)),
        C("RC09", Canonical, "clean up the cup", Do(ActionType.Clean, "cup")),
        C("RC10", Canonical, "look at me", Do(ActionType.Look, You)),

        C("RP01", Paraphrase, "where did my mug go?", Do(ActionType.Find, "cup")),
        C("RP02", Paraphrase, "can you show me my cup", Do(ActionType.Point, "cup")),
        C("RP03", Paraphrase, "wash my mug please", Do(ActionType.Clean, "cup")),
        C("RP04", Paraphrase, "drop the cup in the sink", Move(ActionType.Put, "cup", "sink")),
        C("RP05", Paraphrase, "hand me my cup", Move(ActionType.Bring, "cup", You)),
        C("RP06", Paraphrase, "stick the cup on the kitchen counter", Move(ActionType.Put, "cup", "counter")),
        C("RP07", Paraphrase, "tidy up your cup", Do(ActionType.Clean, "cup")),
        C("RP08", Paraphrase, "fetch my cup", Move(ActionType.Bring, "cup", You)),

        C("RA01", Ambiguous, "put it in the sink", Move(ActionType.Put, "cup", "sink")),
        C("RA02", Ambiguous, "clean up your mess", Do(ActionType.Clean, "cup")),
        C("RA03", Ambiguous, "put the cup on the table", Move(ActionType.Put, "cup", "table")),
        C("RA04", Ambiguous, "where's the thing you were drinking from?", Do(ActionType.Find, "cup")),
        C("RA05", Ambiguous, "look at the cup then point at the desk", Do(ActionType.Look, "cup"), Do(ActionType.Point, "desk")),
        C("RA06", Ambiguous, "could you put my coffee away", Move(ActionType.Put, "cup", "sink")),
    };

    /// Same actions, targets and destinations, in the same order.
    public static bool Matches(TestCase tc, ParseResult r)
    {
        if (r == null || r.Commands.Count != tc.Expected.Length || r.Errors.Count > 0) return false;
        for (int i = 0; i < tc.Expected.Length; i++)
        {
            var e = tc.Expected[i]; var a = r.Commands[i];
            if (a.Action != e.Action || a.Target != e.Target || (a.Destination ?? "") != (e.Destination ?? "")) return false;
        }
        return true;
    }
}
