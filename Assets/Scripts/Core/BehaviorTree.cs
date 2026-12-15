using System;
using System.Collections.Generic;

/// Minimal behavior tree: Selector / Sequence (both with memory), Condition, Action.
public enum BTStatus { Running, Success, Failure }

public abstract class BTNode
{
    public readonly string Name;
    protected BTNode(string name) { Name = name; }
    public abstract BTStatus Tick();
    public virtual void Reset() { }
}

public abstract class BTComposite : BTNode
{
    protected readonly List<BTNode> Children;
    protected int Index;
    protected BTComposite(string name, BTNode[] children) : base(name) { Children = new List<BTNode>(children); }
    public BTNode Current => Index < Children.Count ? Children[Index] : null;
    public override void Reset() { Index = 0; foreach (var c in Children) c.Reset(); }
}

/// Runs children in order until one fails.
public class BTSequence : BTComposite
{
    public BTSequence(string name, params BTNode[] children) : base(name, children) { }
    public override BTStatus Tick()
    {
        while (Index < Children.Count)
        {
            var s = Children[Index].Tick();
            if (s == BTStatus.Running) return BTStatus.Running;
            if (s == BTStatus.Failure) { Reset(); return BTStatus.Failure; }
            Index++;
        }
        Reset();
        return BTStatus.Success;
    }
}

/// Tries children in priority order until one succeeds.
public class BTSelector : BTComposite
{
    public BTSelector(string name, params BTNode[] children) : base(name, children) { }
    public override BTStatus Tick()
    {
        while (Index < Children.Count)
        {
            var s = Children[Index].Tick();
            if (s == BTStatus.Running) return BTStatus.Running;
            if (s == BTStatus.Success) { Reset(); return BTStatus.Success; }
            Index++;
        }
        Reset();
        return BTStatus.Failure;
    }
}

public class BTCondition : BTNode
{
    readonly Func<bool> _check;
    public BTCondition(string name, Func<bool> check) : base(name) { _check = check; }
    public override BTStatus Tick() => _check() ? BTStatus.Success : BTStatus.Failure;
}

public class BTAction : BTNode
{
    readonly Action _onEnter;
    readonly Func<BTStatus> _onTick;
    bool _started;
    public static event Action<string> Entered;

    public BTAction(string name, Action onEnter, Func<BTStatus> onTick) : base(name) { _onEnter = onEnter; _onTick = onTick; }

    public override BTStatus Tick()
    {
        if (!_started) { _started = true; Entered?.Invoke(Name); _onEnter?.Invoke(); }
        var s = _onTick();
        if (s != BTStatus.Running) _started = false;
        return s;
    }

    public override void Reset() { _started = false; }
}
