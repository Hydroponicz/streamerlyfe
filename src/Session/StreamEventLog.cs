using System.Collections.Generic;
using System.Linq;
using Godot;

namespace StreamerLyfe;

public record StreamEvent(double Time, string Kind, string Text);

/// <summary>
/// What happened on this player's stream, in plain sentences. The virtual chat reacts to it and the
/// challenge judge reads it.
/// </summary>
public class StreamEventLog
{
    private readonly List<StreamEvent> _events = new();
    private int _chatMark;

    public void Add(string kind, string text)
    {
        _events.Add(new StreamEvent(Time.GetTicksMsec() / 1000.0, kind, text));
        if (_events.Count > 60)
        {
            _events.RemoveAt(0);
            _chatMark = Mathf.Max(0, _chatMark - 1);
        }
    }

    /// <summary>Events since the last virtual-chat update (and moves the mark forward).</summary>
    public List<StreamEvent> TakeForChat()
    {
        var list = _events.Skip(_chatMark).ToList();
        _chatMark = _events.Count;
        return list;
    }

    public List<StreamEvent> Recent(int count) => _events.Skip(Mathf.Max(0, _events.Count - count)).ToList();

    public static string Format(IEnumerable<StreamEvent> events)
        => string.Join("\n", events.Select(e => "- " + e.Text));
}
