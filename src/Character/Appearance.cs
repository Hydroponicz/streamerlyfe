using System;

namespace StreamerLyfe;

public enum HatType { None, Cap, Beanie, TopHat, TrafficCone, Crown, PartyHat }

public enum FaceType { Happy, Sleepy, Googly }

/// <summary>Everything the lobby lets a player customize. Synced as JSON.</summary>
public class Appearance
{
    public string BodyColor { get; set; } = "#f2c094";
    public string ShirtColor { get; set; } = "#3a7bd5";
    public string PantsColor { get; set; } = "#2d2d3a";
    public HatType Hat { get; set; } = HatType.Cap;
    public string HatColor { get; set; } = "#e94b3c";
    public FaceType Face { get; set; } = FaceType.Happy;
    public bool Sunglasses { get; set; }

    public static readonly string[] Palette =
    {
        "#f2c094", "#c68642", "#8d5524", "#ffdbac", "#e94b3c", "#ff8c42", "#ffd23f", "#3bceac", "#0ead69",
        "#3a7bd5", "#6a4c93", "#ff5d8f", "#2d2d3a", "#f5f5f5", "#7bdff2", "#b2f7ef",
    };

    public static Appearance Random(Random rng)
    {
        string Pick() => Palette[rng.Next(Palette.Length)];
        return new Appearance
        {
            BodyColor = Pick(),
            ShirtColor = Pick(),
            PantsColor = Pick(),
            Hat = (HatType)rng.Next(Enum.GetValues<HatType>().Length),
            HatColor = Pick(),
            Face = (FaceType)rng.Next(Enum.GetValues<FaceType>().Length),
            Sunglasses = rng.NextDouble() < 0.3,
        };
    }

    public string ToJson() => JsonUtil.ToJson(this);

    public static Appearance FromJson(string json) => JsonUtil.FromJson<Appearance>(json);
}
