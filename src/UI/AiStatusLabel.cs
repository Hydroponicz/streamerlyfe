using Godot;

namespace StreamerLyfe;

/// <summary>Small live line showing whether this PC's AI is warming up, ready or missing.</summary>
public partial class AiStatusLabel : Label
{
    public AiStatusLabel(int fontSize = 15)
    {
        AddThemeFontSizeOverride("font_size", fontSize);
        AutowrapMode = TextServer.AutowrapMode.WordSmart;
        HorizontalAlignment = HorizontalAlignment.Center;
    }

    public override void _EnterTree()
    {
        AiServices.Instance.Runtime.Changed += Refresh;
        Refresh();
    }

    public override void _ExitTree() => AiServices.Instance.Runtime.Changed -= Refresh;

    private void Refresh()
    {
        var rt = AiServices.Instance.Runtime;
        Text = rt.Summary();
        var c = rt.Llm.State switch
        {
            AiServiceState.Ready => new Color(0.6f, 1f, 0.7f),
            AiServiceState.Starting => new Color(1f, 0.9f, 0.5f),
            AiServiceState.Failed or AiServiceState.Missing => new Color(1f, 0.55f, 0.5f),
            _ => new Color(0.75f, 0.75f, 0.85f),
        };
        AddThemeColorOverride("font_color", c);
        TooltipText = rt.Llm.State is AiServiceState.Failed or AiServiceState.Missing
            ? rt.Llm.Detail + "\nNPCs will use simple canned lines until the AI works."
            : "";
    }
}
