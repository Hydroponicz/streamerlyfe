namespace StreamerLyfe;

/// <summary>Global flags the HUD sets so gameplay input knows when a menu or text box has focus.</summary>
public static class UiState
{
    public static bool Typing;
    public static bool Paused;
    public static bool Blocking => Typing || Paused;
}
