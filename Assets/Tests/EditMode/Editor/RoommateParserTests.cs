// AI USAGE: Written with assistance from Claude (Anthropic, Claude Code).
// The team reviewed, tested and can explain this file.

using System.Collections.Generic;
using System.Linq;
using LookAtThat;
using NUnit.Framework;
using UnityEngine;

/// EditMode tests for the keyword parser on RoommateCommandTestSet (#8).
/// The targets are built with RoommateConsole.Register, so they carry the same words as in the apartment.
public class RoommateParserTests
{
    static readonly string[] PlaceIds = { "sink", "counter", "desk", "table", "coffee_table", "couch" };

    readonly List<GameObject> _objects = new List<GameObject>();
    List<SceneTarget> _targets;
    RoommateKeywordParser _parser;

    [OneTimeSetUp]
    public void BuildTargets()
    {
        _targets = new List<SceneTarget>();
        var cup = Make("cup");
        cup.AddComponent<Cup>();
        _targets.Add(RoommateConsole.Register(cup, "cup"));
        foreach (var id in PlaceIds) _targets.Add(RoommateConsole.Register(Make(id), id));
        _targets.Add(RoommateConsole.Register(Make("player"), RoommateKeywordParser.PlayerId));
        _parser = new RoommateKeywordParser();
    }

    [OneTimeTearDown]
    public void DestroyTargets()
    {
        foreach (var go in _objects) Object.DestroyImmediate(go);
    }

    GameObject Make(string name)
    {
        var go = new GameObject("test_" + name);
        _objects.Add(go);
        return go;
    }

    static IEnumerable<TestCaseData> Category(string cat) =>
        RoommateCommandTestSet.Cases.Where(c => c.Category == cat)
            .Select(c => new TestCaseData(c).SetName($"{c.Id} {c.Text}"));

    static IEnumerable<TestCaseData> CanonicalCases() => Category(RoommateCommandTestSet.Canonical);
    static IEnumerable<TestCaseData> AmbiguousCases() => Category(RoommateCommandTestSet.Ambiguous);

    static string Describe(ParseResult r) =>
        string.Join(" ", r.Commands.Select(c => c.ToJson())) +
        (r.Errors.Count > 0 ? " errors: " + string.Join("; ", r.Errors) : "");

    [Test]
    public void TestSetHasAtLeast36UniqueCases()
    {
        var ids = RoommateCommandTestSet.Cases.Select(c => c.Id).ToList();
        Assert.That(ids.Count, Is.GreaterThanOrEqualTo(36));
        Assert.That(ids.Distinct().Count(), Is.EqualTo(ids.Count), "duplicate test case id");
    }

    [TestCaseSource(nameof(CanonicalCases))]
    public void CanonicalParsesToExpectedPayload(TestCase tc)
    {
        var r = _parser.ParseNow(tc.Text, _targets);
        Assert.That(RoommateCommandTestSet.Matches(tc, r), Is.True,
            $"expected {string.Join(" ", tc.Expected.Select(e => e.ToJson()))}, got {Describe(r)}");
    }

    /// An ambiguous request must either be understood correctly or be refused with an error.
    /// A wrong command with no error is a guess, and the robot would act on it.
    [TestCaseSource(nameof(AmbiguousCases))]
    public void AmbiguousIsCorrectOrAnErrorNeverAGuess(TestCase tc)
    {
        var r = _parser.ParseNow(tc.Text, _targets);
        if (RoommateCommandTestSet.Matches(tc, r)) return;
        Assert.That(r.Errors, Is.Not.Empty, $"guessed without an error: {Describe(r)}");
    }

    /// Not a pass/fail check: logs the keyword parser's score per category for the comparison in #3.
    [Test]
    public void ReportKeywordScore()
    {
        var lines = new List<string>();
        foreach (var cat in new[] { RoommateCommandTestSet.Canonical, RoommateCommandTestSet.Paraphrase, RoommateCommandTestSet.Ambiguous })
        {
            var cases = RoommateCommandTestSet.Cases.Where(c => c.Category == cat).ToList();
            var failed = cases.Where(c => !RoommateCommandTestSet.Matches(c, _parser.ParseNow(c.Text, _targets))).ToList();
            lines.Add($"{cat}: {cases.Count - failed.Count}/{cases.Count}" +
                      (failed.Count > 0 ? " (missed " + string.Join(", ", failed.Select(c => c.Id)) + ")" : ""));
        }
        foreach (var c in RoommateCommandTestSet.Cases)
            lines.Add($"  {c.Id} {(RoommateCommandTestSet.Matches(c, _parser.ParseNow(c.Text, _targets)) ? "ok  " : "MISS")} " +
                      $"\"{c.Text}\" -> {Describe(_parser.ParseNow(c.Text, _targets))}");
        Debug.Log("[parser tests] keyword parser score\n" + string.Join("\n", lines));
        Assert.Pass(string.Join("\n", lines));
    }
}
