/// Plain-English names and phrases for what is shown on screen ("on the coffee table", "in the sink").
public static class Plain
{
    /// "coffee_table" → "coffee table".
    public static string Name(string id) => string.IsNullOrEmpty(id) ? "" : id.Replace('_', ' ');

    /// Where something is: "in the sink", "on the desk", "in its hand" (or "in my hand" when the robot says it).
    public static string At(string loc, bool robotSpeaking = false)
    {
        if (string.IsNullOrEmpty(loc)) return "somewhere unknown";
        if (loc == "hand") return robotSpeaking ? "in my hand" : "in the robot's hand";
        if (loc == "sink") return "in the sink";
        if (loc == "floor") return "on the floor";
        return $"on the {Name(loc)}";
    }

    /// First letter upper-case and a full stop, for speech: "your cup is on the desk" → "Your cup is on the desk."
    public static string Sentence(string s)
    {
        if (string.IsNullOrEmpty(s)) return s;
        s = Capital(s.Trim());
        char last = s[s.Length - 1];
        return last == '.' || last == '!' || last == '?' ? s : s + ".";
    }

    public static string Capital(string s) =>
        string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);
}
