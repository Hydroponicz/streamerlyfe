using System;
using Godot;

namespace StreamerLyfe;

/// <summary>Small helpers for building UI in code.</summary>
public static class UiKit
{
    public static readonly Color PanelBg = new(0.06f, 0.05f, 0.1f, 0.78f);
    public static readonly Color Accent = new(1f, 0.35f, 0.75f);
    public static readonly Color Live = new(0.95f, 0.15f, 0.2f);

    public static StyleBoxFlat Box(Color bg, int radius = 12, int pad = 12)
    {
        var sb = new StyleBoxFlat { BgColor = bg };
        sb.SetCornerRadiusAll(radius);
        sb.SetContentMarginAll(pad);
        return sb;
    }

    public static PanelContainer Panel(Color? bg = null, int pad = 12)
    {
        var p = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        p.AddThemeStyleboxOverride("panel", Box(bg ?? PanelBg, 12, pad));
        return p;
    }

    public static Label Label(string text, int size = 18, Color? color = null)
    {
        var l = new Label { Text = text, MouseFilter = Control.MouseFilterEnum.Ignore };
        l.AddThemeFontSizeOverride("font_size", size);
        if (color.HasValue) l.AddThemeColorOverride("font_color", color.Value);
        l.AddThemeColorOverride("font_outline_color", Colors.Black);
        l.AddThemeConstantOverride("outline_size", size >= 28 ? 8 : 4);
        return l;
    }

    public static Button Button(string text, Action onPressed, int size = 20)
    {
        var b = new Button { Text = text, CustomMinimumSize = new Vector2(0, 42) };
        b.AddThemeFontSizeOverride("font_size", size);
        if (onPressed != null) b.Pressed += onPressed;
        return b;
    }

    public static LineEdit Edit(string text, string placeholder = "", int minWidth = 240)
    {
        var e = new LineEdit { Text = text ?? "", PlaceholderText = placeholder, CustomMinimumSize = new Vector2(minWidth, 36) };
        e.AddThemeFontSizeOverride("font_size", 17);
        return e;
    }

    public static RichTextLabel Rich(int size = 17, bool fit = false)
    {
        var r = new RichTextLabel { BbcodeEnabled = true, FitContent = fit, ScrollActive = !fit, MouseFilter = Control.MouseFilterEnum.Ignore };
        r.AddThemeFontSizeOverride("normal_font_size", size);
        r.AddThemeFontSizeOverride("bold_font_size", size);
        r.AddThemeColorOverride("font_outline_color", Colors.Black);
        r.AddThemeConstantOverride("outline_size", 4);
        return r;
    }

    public static VBoxContainer VBox(int sep = 8) { var v = new VBoxContainer(); v.AddThemeConstantOverride("separation", sep); return v; }

    public static HBoxContainer HBox(int sep = 8) { var h = new HBoxContainer(); h.AddThemeConstantOverride("separation", sep); return h; }

    public static HBoxContainer Row(string label, Control field, int labelWidth = 190)
    {
        var h = HBox();
        var l = Label(label, 17);
        l.CustomMinimumSize = new Vector2(labelWidth, 0);
        h.AddChild(l);
        field.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        h.AddChild(field);
        return h;
    }

    public static string Escape(string s) => (s ?? "").Replace("[", "[lb]");

    public static string ColorFor(string name)
    {
        int h = 0;
        foreach (var c in name ?? "") h = h * 31 + c;
        var col = Color.FromHsv(Math.Abs(h % 360) / 360f, 0.55f, 1f);
        return col.ToHtml(false);
    }

    public static string Clock(float seconds)
    {
        int s = Mathf.Max(0, Mathf.CeilToInt(seconds));
        return $"{s / 60}:{s % 60:00}";
    }

    public static Control FullRect(Control c)
    {
        c.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        return c;
    }
}
