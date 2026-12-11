using Godot;

namespace StreamerLyfe;

/// <summary>Registers input actions in code so project.godot stays readable.</summary>
public static class InputSetup
{
    public static void Register()
    {
        AddKey("move_forward", Key.W, Key.Up);
        AddKey("move_back", Key.S, Key.Down);
        AddKey("move_left", Key.A, Key.Left);
        AddKey("move_right", Key.D, Key.Right);
        AddKey("sprint", Key.Shift);
        AddKey("jump", Key.Space);
        AddKey("flip_camera", Key.C);
        AddKey("raise_stick", Key.Q);
        AddKey("shove", Key.F);
        AddKey("push_to_talk", Key.V);
        AddKey("type_to_npc", Key.T);
        AddKey("pause", Key.Escape);
        AddKey("debug_chat", Key.F2);
        AddKey("toggle_scoreboard", Key.Tab);
        AddMouse("shove", MouseButton.Left);
    }

    private static void EnsureAction(string action)
    {
        if (!InputMap.HasAction(action))
            InputMap.AddAction(action);
    }

    private static void AddKey(string action, params Key[] keys)
    {
        EnsureAction(action);
        foreach (var k in keys)
            InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = k });
    }

    private static void AddMouse(string action, MouseButton button)
    {
        EnsureAction(action);
        InputMap.ActionAddEvent(action, new InputEventMouseButton { ButtonIndex = button });
    }
}
