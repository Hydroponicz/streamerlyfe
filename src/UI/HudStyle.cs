using Godot;

namespace StreamerLyfe;

/// <summary>Look of the phone streaming app overlay: dark translucent pills with a thin light border.</summary>
public static class HudStyle
{
    public static readonly Color PillBg = new(0f, 0f, 0f, 0.56f);
    public static readonly Color Border = new(1f, 1f, 1f, 0.24f);
    public static readonly Color Dim = new(1f, 1f, 1f, 0.6f);
    public static readonly Color Rec = new(0.93f, 0.18f, 0.2f);
    public static readonly Color Good = new(0.35f, 0.9f, 0.45f);
    public static readonly Color Warn = new(1f, 0.8f, 0.25f);

    public static StyleBoxFlat Box(Color? bg = null, Color? border = null, int radius = 10, int padX = 9, int padY = 4)
    {
        var sb = new StyleBoxFlat { BgColor = bg ?? PillBg, BorderColor = border ?? Border, AntiAliasing = true };
        sb.SetBorderWidthAll(1);
        sb.SetCornerRadiusAll(radius);
        sb.ContentMarginLeft = sb.ContentMarginRight = padX;
        sb.ContentMarginTop = sb.ContentMarginBottom = padY;
        return sb;
    }

    public static PanelContainer Pill(Control content = null, Color? bg = null, Color? border = null, int radius = 10, int padX = 9, int padY = 4)
    {
        var p = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        p.AddThemeStyleboxOverride("panel", Box(bg, border, radius, padX, padY));
        if (content != null) p.AddChild(content);
        return p;
    }

    public static void Restyle(PanelContainer p, Color? bg = null, Color? border = null, int radius = 10, int padX = 9, int padY = 4)
        => p.AddThemeStyleboxOverride("panel", Box(bg, border, radius, padX, padY));

    public static Label Text(string text, int size = 14, Color? color = null)
    {
        var l = new Label { Text = text, MouseFilter = Control.MouseFilterEnum.Ignore };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", color ?? Colors.White);
        l.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.7f));
        l.AddThemeConstantOverride("shadow_offset_x", 1);
        l.AddThemeConstantOverride("shadow_offset_y", 1);
        return l;
    }

    public static RichTextLabel Rich(int size, bool fit = true)
    {
        var r = new RichTextLabel { BbcodeEnabled = true, FitContent = fit, ScrollActive = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        r.AddThemeFontSizeOverride("normal_font_size", size);
        r.AddThemeFontSizeOverride("bold_font_size", size);
        r.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.85f));
        r.AddThemeConstantOverride("outline_size", 4);
        return r;
    }

    public static HBoxContainer Row(int sep, params Control[] children)
    {
        var h = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        h.AddThemeConstantOverride("separation", sep);
        foreach (var c in children) h.AddChild(c);
        return h;
    }

    public static VBoxContainer Column(int sep, params Control[] children)
    {
        var v = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        v.AddThemeConstantOverride("separation", sep);
        foreach (var c in children) v.AddChild(c);
        return v;
    }

    /// <summary>
    /// Pins a control to a point given by an anchor preset (corner, edge middle or centre) plus an offset,
    /// and lets it grow from there in the given directions to its minimum size.
    /// </summary>
    public static T Place<T>(T c, Control.LayoutPreset preset, Vector2 offset, Control.GrowDirection growH, Control.GrowDirection growV) where T : Control
    {
        c.SetAnchorsPreset(preset);
        // Collapse the anchors to a single point so the offsets measure from it.
        c.AnchorRight = c.AnchorLeft = preset switch
        {
            Control.LayoutPreset.TopRight or Control.LayoutPreset.BottomRight or Control.LayoutPreset.CenterRight => 1f,
            Control.LayoutPreset.CenterTop or Control.LayoutPreset.CenterBottom or Control.LayoutPreset.Center => 0.5f,
            _ => 0f,
        };
        c.AnchorBottom = c.AnchorTop = preset switch
        {
            Control.LayoutPreset.BottomLeft or Control.LayoutPreset.BottomRight or Control.LayoutPreset.CenterBottom => 1f,
            Control.LayoutPreset.CenterLeft or Control.LayoutPreset.CenterRight or Control.LayoutPreset.Center => 0.5f,
            _ => 0f,
        };
        c.OffsetLeft = c.OffsetRight = offset.X;
        c.OffsetTop = c.OffsetBottom = offset.Y;
        c.GrowHorizontal = growH;
        c.GrowVertical = growV;
        return c;
    }

    public static string Thousands(float v) => ((int)v).ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
}
