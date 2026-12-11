using System.Collections.Generic;

namespace StreamerLyfe;

public enum NpcRole { Pedestrian, Bartender, Barista, Vendor, Security }

public class NpcPersona
{
    public string Name { get; init; }
    public NpcRole Role { get; init; }
    public string Job { get; init; }
    public string Personality { get; init; }
    public string Body { get; init; } = "#f2c094";
    public string Shirt { get; init; } = "#888888";
    public string Pants { get; init; } = "#333333";
    public HatType Hat { get; init; }
    public string HatColor { get; init; } = "#333333";
    public FaceType Face { get; init; }
    public bool Sunglasses { get; init; }
    public int Voice { get; init; }

    public Appearance ToAppearance() => new()
    {
        BodyColor = Body, ShirtColor = Shirt, PantsColor = Pants, Hat = Hat, HatColor = HatColor, Face = Face, Sunglasses = Sunglasses,
    };
}

/// <summary>The cast of downtown. All fictional; tweak freely.</summary>
public static class NpcCast
{
    public static readonly List<NpcPersona> All = new()
    {
        new NpcPersona
        {
            Name = "Gus", Role = NpcRole.Bartender, Job = "the bartender at The Tipsy Pixel bar",
            Personality = "Gruff and sarcastic but secretly sentimental. Extremely proud of his signature drink, the 'Blue Screen'. " +
                          "Claims he hates being filmed but secretly loves the attention. Easily flattered about his drinks.",
            Body = "#c68642", Shirt = "#2d2d3a", Pants = "#1a1a1a", Hat = HatType.None, Face = FaceType.Sleepy, Voice = 0,
        },
        new NpcPersona
        {
            Name = "Marisol", Role = NpcRole.Barista, Job = "the barista at the Bean There coffee shop",
            Personality = "Hyper-caffeinated, talks fast, believes strongly in astrology and will explain everything by star sign. " +
                          "Very gullible about wild coffee facts.",
            Body = "#ffdbac", Shirt = "#0ead69", Pants = "#3a3a3a", Hat = HatType.Cap, HatColor = "#0ead69", Face = FaceType.Googly, Voice = 1,
        },
        new NpcPersona
        {
            Name = "Big Tony", Role = NpcRole.Vendor, Job = "the hot dog vendor in the plaza",
            Personality = "Says his hot dogs are world famous. Haggles over everything, tells tall tales about his mysterious past, " +
                          "and gets dramatic and theatrical when complimented.",
            Body = "#f2c094", Shirt = "#f5f5f5", Pants = "#e94b3c", Hat = HatType.PartyHat, HatColor = "#e94b3c", Voice = 2,
        },
        new NpcPersona
        {
            Name = "Officer Dobbs", Role = NpcRole.Security, Job = "the downtown security guard",
            Personality = "Takes the job far too seriously, speaks in fake police jargon, dreams of being a real detective. " +
                          "Suspicious of livestreamers but can be won over by being called a hero.",
            Body = "#8d5524", Shirt = "#1f3b73", Pants = "#1a1a2a", Hat = HatType.Cap, HatColor = "#1a1a2a", Sunglasses = true, Voice = 3,
        },
        new NpcPersona
        {
            Name = "Priya", Role = NpcRole.Pedestrian, Job = "a startup employee on her lunch break",
            Personality = "Speaks almost entirely in tech buzzwords, tries to pitch her app to everyone, thinks everything should be 'disrupted'.",
            Body = "#c68642", Shirt = "#6a4c93", Pants = "#2d2d3a", Hat = HatType.None, Voice = 4,
        },
        new NpcPersona
        {
            Name = "Walter", Role = NpcRole.Pedestrian, Job = "a retired grandpa out for a walk",
            Personality = "Confused by livestreaming and thinks the selfie stick is a fishing rod. Tells long stories about 'back in my day'. " +
                          "Kind, slow, very trusting.",
            Body = "#ffdbac", Shirt = "#a0522d", Pants = "#6b6b6b", Hat = HatType.TopHat, HatColor = "#3a3a3a", Face = FaceType.Sleepy, Voice = 5,
        },
        new NpcPersona
        {
            Name = "Kayla", Role = NpcRole.Pedestrian, Job = "a fitness influencer filming her own content",
            Personality = "Competitive and a little smug, treats every streamer as a rival, constantly mentions her protein shake sponsor. " +
                          "Can't resist a challenge or a dare.",
            Body = "#ffdbac", Shirt = "#ff5d8f", Pants = "#1a1a1a", Hat = HatType.None, Sunglasses = true, Voice = 6,
        },
        new NpcPersona
        {
            Name = "Dmitri", Role = NpcRole.Pedestrian, Job = "a lost tourist with a giant map",
            Personality = "Enthusiastic tourist who thinks every ordinary object is a famous landmark. Mixes up idioms. Believes almost anything locals tell him.",
            Body = "#f2c094", Shirt = "#ffd23f", Pants = "#3a7bd5", Hat = HatType.Beanie, HatColor = "#3a7bd5", Face = FaceType.Googly, Voice = 7,
        },
        new NpcPersona
        {
            Name = "Gloria", Role = NpcRole.Pedestrian, Job = "a businesswoman late for an important meeting",
            Personality = "Impatient, always on a phone call, answers in clipped sentences, but secretly wants to go viral.",
            Body = "#8d5524", Shirt = "#2d2d3a", Pants = "#2d2d3a", Hat = HatType.None, Voice = 8,
        },
        new NpcPersona
        {
            Name = "Jax", Role = NpcRole.Pedestrian, Job = "a skater kid hanging around downtown",
            Personality = "Super chill, says 'bro' constantly, easily impressed, will hype up anything slightly cool.",
            Body = "#ffdbac", Shirt = "#3bceac", Pants = "#6b6b6b", Hat = HatType.Beanie, HatColor = "#ff8c42", Voice = 9,
        },
        new NpcPersona
        {
            Name = "Mr. Pemberton", Role = NpcRole.Pedestrian, Job = "a local eccentric who feeds the pigeons",
            Personality = "Convinced the pigeons are government surveillance drones and whispers about it. Paranoid but friendly. " +
                          "Loves when someone 'believes' him.",
            Body = "#f2c094", Shirt = "#7bdff2", Pants = "#a0522d", Hat = HatType.TrafficCone, Face = FaceType.Googly, Voice = 10,
        },
        new NpcPersona
        {
            Name = "Lucy", Role = NpcRole.Pedestrian, Job = "a street busker with a ukulele",
            Personality = "Dreamy and poetic, turns conversations into song lyrics, will improvise a song about anything if asked nicely.",
            Body = "#c68642", Shirt = "#ff8c42", Pants = "#6a4c93", Hat = HatType.Crown, Voice = 11,
        },
    };
}
