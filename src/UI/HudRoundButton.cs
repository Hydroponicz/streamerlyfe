using Godot;

namespace StreamerLyfe;

/// <summary>A round phone-app button with a line icon and the keyboard key under it. Display only.</summary>
public partial class HudRoundButton : Control
{
    private readonly HudIcon _icon;
    private readonly Label _key;
    private readonly float _diameter;
    private bool _lit;
    private Color _litColor = new(0.95f, 0.2f, 0.25f);

    /// <summary>Shows a small red dot, e.g. for new alerts.</summary>
    public bool Badge { get => _badge; set { if (_badge != value) { _badge = value; QueueRedraw(); } } }
    private bool _badge;

    public HudRoundButton() { }

    public HudRoundButton(HudIconKind kind, float diameter, string key)
    {
        _diameter = diameter;
        CustomMinimumSize = new Vector2(diameter, diameter + (string.IsNullOrEmpty(key) ? 0 : 18));
        Size = CustomMinimumSize;
        MouseFilter = MouseFilterEnum.Ignore;
        _icon = new HudIcon(kind, diameter * 0.52f) { Position = new Vector2(diameter * 0.24f, diameter * 0.24f) };
        _icon.Size = _icon.CustomMinimumSize;
        AddChild(_icon);
        if (!string.IsNullOrEmpty(key))
        {
            _key = HudStyle.Text(key, 11, new Color(1, 1, 1, 0.55f));
            _key.HorizontalAlignment = HorizontalAlignment.Center;
            _key.Position = new Vector2(0, diameter + 1);
            _key.Size = new Vector2(diameter, 16);
            AddChild(_key);
        }
    }

    public void SetState(bool lit, HudIconKind? icon = null, Color? litColor = null)
    {
        bool changed = lit != _lit || (icon.HasValue && icon.Value != _icon.Kind) || (litColor.HasValue && litColor.Value != _litColor);
        _lit = lit;
        if (icon.HasValue) _icon.Kind = icon.Value;
        if (litColor.HasValue) _litColor = litColor.Value;
        if (!changed) return;
        _icon.QueueRedraw();
        QueueRedraw();
    }

    public override void _Draw()
    {
        float r = _diameter / 2f;
        var c = new Vector2(r, r);
        DrawCircle(c, r, _lit ? _litColor : new Color(0.12f, 0.12f, 0.14f, 0.62f));
        DrawArc(c, r - 0.5f, 0, Mathf.Tau, 40, new Color(1, 1, 1, 0.18f), 1.2f, true);
        if (_badge) DrawCircle(c + new Vector2(r * 0.68f, -r * 0.68f), 5f, new Color(1f, 0.25f, 0.3f));
    }
}
