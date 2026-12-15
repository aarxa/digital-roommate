// AI USAGE: Written with assistance from Claude (Anthropic, Claude Code).
// The team reviewed, tested and can explain this file.

using System;
using System.Collections.Generic;

namespace LookAtThat
{
    /// <summary>
    /// Text -> ParseResult. Callback-based on purpose: the cloud LLM parser (next milestone) answers
    /// after a network round trip, while the local keyword baseline calls back immediately.
    /// The kinematics layer never knows which parser produced the payload.
    /// </summary>
    public interface ICommandParser
    {
        string Name { get; }
        void Parse(string text, IReadOnlyList<SceneTarget> targets, Action<ParseResult> onDone);
    }
}
