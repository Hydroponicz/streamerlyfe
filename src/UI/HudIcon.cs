using Godot;

namespace StreamerLyfe;

public enum HudIconKind { Person, Heart, Menu, Bell, Shutter, Flip, Mic, MicOff, Shield, Warning, Pin, Raise }

/// <summary>Simple line icons drawn in code (the default font has no icon glyphs).</summary>
public partial class HudIcon : Control
{
    public HudIconKind Kind;
    public Color Tint = Colors.White;

    public HudIcon(HudIconKind kind, float size, Color? tint = null)
    {
        Kind = kind;
        Tint = tint ?? Colors.White;
        CustomMinimumSize = new Vector2(size, size);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public HudIcon() { }

    public override void _Draw()
    {
        var s = Size;
        float u = Mathf.Min(s.X, s.Y);
        var c = s / 2f;
        float w = Mathf.Max(1.5f, u * 0.09f);
        var t = Tint;
        switch (Kind)
        {
            case HudIconKind.Person:
                DrawCircle(c + new Vector2(0, -u * 0.18f), u * 0.17f, t);
                DrawArc(c + new Vector2(0, u * 0.38f), u * 0.34f, Mathf.Pi, Mathf.Tau, 20, t, w * 1.3f);
                break;
            case HudIconKind.Heart:
                DrawCircle(c + new Vector2(-u * 0.15f, -u * 0.08f), u * 0.17f, t);
                DrawCircle(c + new Vector2(u * 0.15f, -u * 0.08f), u * 0.17f, t);
                DrawColoredPolygon(new[] { c + new Vector2(-u * 0.31f, -u * 0.02f), c + new Vector2(u * 0.31f, -u * 0.02f), c + new Vector2(0, u * 0.34f) }, t);
                break;
            case HudIconKind.Menu:
                for (int i = -1; i <= 1; i++) DrawCircle(c + new Vector2(0, i * u * 0.22f), u * 0.07f, t);
                break;
            case HudIconKind.Bell:
                DrawArc(c + new Vector2(0, -u * 0.02f), u * 0.22f, Mathf.Pi, Mathf.Tau, 16, t, w);
                DrawLine(c + new Vector2(-u * 0.22f, -u * 0.02f), c + new Vector2(-u * 0.25f, u * 0.2f), t, w);
                DrawLine(c + new Vector2(u * 0.22f, -u * 0.02f), c + new Vector2(u * 0.25f, u * 0.2f), t, w);
                DrawLine(c + new Vector2(-u * 0.32f, u * 0.2f), c + new Vector2(u * 0.32f, u * 0.2f), t, w);
                DrawCircle(c + new Vector2(0, u * 0.3f), u * 0.06f, t);
                break;
            case HudIconKind.Shutter:
                DrawArc(c, u * 0.32f, 0, Mathf.Tau, 24, t, w);
                for (int i = 0; i < 6; i++)
                {
                    float a = i * Mathf.Tau / 6f;
                    var p = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * u * 0.32f;
                    var q = c + new Vector2(Mathf.Cos(a + 2.1f), Mathf.Sin(a + 2.1f)) * u * 0.12f;
                    DrawLine(p, q, t, w * 0.8f);
                }
                break;
            case HudIconKind.Flip:
                DrawArc(c, u * 0.28f, -2.6f, 0.3f, 14, t, w);
                DrawArc(c, u * 0.28f, 0.55f, 3.45f, 14, t, w);
                DrawColoredPolygon(Arrow(c + new Vector2(Mathf.Cos(0.3f), Mathf.Sin(0.3f)) * u * 0.28f, new Vector2(-0.3f, 1f), u * 0.13f), t);
                DrawColoredPolygon(Arrow(c + new Vector2(Mathf.Cos(3.45f), Mathf.Sin(3.45f)) * u * 0.28f, new Vector2(0.3f, -1f), u * 0.13f), t);
                break;
            case HudIconKind.Mic:
            case HudIconKind.MicOff:
                DrawRoundedBar(c + new Vector2(0, -u * 0.12f), u * 0.17f, u * 0.38f, t);
                DrawArc(c + new Vector2(0, -u * 0.02f), u * 0.24f, 0, Mathf.Pi, 14, t, w);
                DrawLine(c + new Vector2(0, u * 0.22f), c + new Vector2(0, u * 0.34f), t, w);
                DrawLine(c + new Vector2(-u * 0.12f, u * 0.34f), c + new Vector2(u * 0.12f, u * 0.34f), t, w);
                if (Kind == HudIconKind.MicOff)
                    DrawLine(c + new Vector2(-u * 0.3f, -u * 0.34f), c + new Vector2(u * 0.3f, u * 0.34f), t, w * 1.2f);
                break;
            case HudIconKind.Shield:
                DrawColoredPolygon(new[]
                {
                    c + new Vector2(-u * 0.3f, -u * 0.3f), c + new Vector2(u * 0.3f, -u * 0.3f),
                    c + new Vector2(u * 0.26f, u * 0.08f), c + new Vector2(0, u * 0.36f), c + new Vector2(-u * 0.26f, u * 0.08f),
                }, t);
                break;
            case HudIconKind.Warning:
                DrawColoredPolygon(new[] { c + new Vector2(0, -u * 0.36f), c + new Vector2(u * 0.36f, u * 0.3f), c + new Vector2(-u * 0.36f, u * 0.3f) }, t);
                DrawLine(c + new Vector2(0, -u * 0.12f), c + new Vector2(0, u * 0.1f), Colors.Black, w);
                DrawCircle(c + new Vector2(0, u * 0.2f), w * 0.6f, Colors.Black);
                break;
            case HudIconKind.Pin:
                DrawCircle(c + new Vector2(0, -u * 0.12f), u * 0.2f, t);
                DrawLine(c + new Vector2(0, u * 0.05f), c + new Vector2(0, u * 0.38f), t, w);
                break;
            case HudIconKind.Raise:
                DrawLine(c + new Vector2(0, u * 0.34f), c + new Vector2(0, -u * 0.2f), t, w);
                DrawColoredPolygon(Arrow(c + new Vector2(0, -u * 0.2f), new Vector2(0, -1), u * 0.16f), t);
                DrawRect(new Rect2(c + new Vector2(-u * 0.12f, -u * 0.42f), new Vector2(u * 0.24f, u * 0.12f)), t);
                break;
        }
    }

    private static Vector2[] Arrow(Vector2 tip, Vector2 dir, float size)
    {
        dir = dir.Normalized();
        var side = new Vector2(-dir.Y, dir.X);
        return new[] { tip + dir * size, tip - side * size * 0.8f, tip + side * size * 0.8f };
    }

    private void DrawRoundedBar(Vector2 center, float width, float height, Color color)
    {
        float r = width / 2f;
        DrawRect(new Rect2(center.X - r, center.Y - height / 2f + r, width, height - 2 * r), color);
        DrawCircle(new Vector2(center.X, center.Y - height / 2f + r), r, color);
        DrawCircle(new Vector2(center.X, center.Y + height / 2f - r), r, color);
    }
}
