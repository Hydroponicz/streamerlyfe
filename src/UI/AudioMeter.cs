using Godot;

namespace StreamerLyfe;

/// <summary>The phone app's vertical audio level meter: two columns of small squares.</summary>
public partial class AudioMeter : Control
{
    private const int Rows = 22;
    private const float Cell = 9f, Gap = 3f;
    private float _left, _right, _peak;

    public AudioMeter()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        CustomMinimumSize = new Vector2(Cell * 2 + Gap, Rows * (Cell + Gap));
        Size = CustomMinimumSize;
    }

    /// <summary>Call every frame with a 0..1 loudness.</summary>
    public void Feed(float level, float dt)
    {
        float l = Mathf.Clamp(level * (float)GD.RandRange(0.82, 1.08), 0f, 1f);
        float r = Mathf.Clamp(level * (float)GD.RandRange(0.82, 1.08), 0f, 1f);
        // Fast attack, slower release, like a real meter.
        _left = l > _left ? Mathf.Lerp(_left, l, Mathf.Min(1f, dt * 30f)) : Mathf.Lerp(_left, l, Mathf.Min(1f, dt * 6f));
        _right = r > _right ? Mathf.Lerp(_right, r, Mathf.Min(1f, dt * 30f)) : Mathf.Lerp(_right, r, Mathf.Min(1f, dt * 6f));
        _peak = Mathf.Max(Mathf.Max(_left, _right), _peak - dt * 0.4f);
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawColumn(0, _left);
        DrawColumn(Cell + Gap, _right);
    }

    private void DrawColumn(float x, float level)
    {
        int lit = Mathf.RoundToInt(level * Rows);
        int peakRow = Mathf.RoundToInt(_peak * Rows) - 1;
        for (int i = 0; i < Rows; i++)
        {
            float y = (Rows - 1 - i) * (Cell + Gap);
            float f = i / (float)(Rows - 1);
            var on = f > 0.86f ? new Color(1f, 0.3f, 0.25f) : f > 0.68f ? new Color(1f, 0.85f, 0.2f) : new Color(0.3f, 0.9f, 0.35f);
            var color = i < lit || i == peakRow ? on : new Color(0.3f, 0.9f, 0.35f, 0.16f);
            DrawRect(new Rect2(x, y, Cell, Cell), color);
        }
    }
}
