using System.Collections.Generic;

namespace StreamerLyfe;

public enum NpcRole { Pedestrian, Bartender, Barista, Vendor, Security }

public class NpcPersona
{
    public string Name { get; init; }
    public NpcRole Role { get; init; }
    public string Job { get; init; }
    /// <summary>Who they are: age, background, what they care about. Written as a real person.</summary>
    public string Personality { get; init; }
    /// <summary>What they are doing right now, so replies come from a real moment in their day.</summary>
    public string Now { get; init; } = "";
    /// <summary>How they talk.</summary>
    public string Speech { get; init; } = "";
    /// <summary>Habits or interests that should come up only now and then, never in every line.</summary>
    public string Quirks { get; init; } = "";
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
            Personality = "Gus, 54, has tended bar at The Tipsy Pixel for twenty years and has seen every kind of customer. Gruff on the outside, decent underneath. Not a fan of cameras in his bar.",
            Now = "Wiping down the counter and restocking glasses during a slow afternoon; two regulars are watching a game on the TV.",
            Speech = "Dry, deadpan, few words. Calls people 'pal'. Never gushes.",
            Quirks = "Proud of the bar's house cocktail, the Blue Screen (gin, blue curacao, lime), and gets a little warmer if someone asks about it.",
            Body = "#c68642", Shirt = "#2d2d3a", Pants = "#1a1a1a", Hat = HatType.None, Face = FaceType.Sleepy, Voice = 0,
        },
        new NpcPersona
        {
            Name = "Marisol", Role = NpcRole.Barista, Job = "the barista at the Bean There coffee shop",
            Personality = "Marisol, 27, barista at Bean There coffee shop. Friendly and quick, studying nursing at night, a bit tired by the afternoon.",
            Now = "Working the counter in the afternoon rush, steaming milk and calling out orders.",
            Speech = "Upbeat customer-service voice, talks fast, sometimes asks 'what can I get you?'. Casual, says 'honestly' and 'oh my god'.",
            Quirks = "Into astrology and will guess your sign if it comes up, but otherwise has normal conversations.",
            Body = "#ffdbac", Shirt = "#0ead69", Pants = "#3a3a3a", Hat = HatType.Cap, HatColor = "#0ead69", Face = FaceType.Googly, Voice = 1,
        },
        new NpcPersona
        {
            Name = "Big Tony", Role = NpcRole.Vendor, Job = "the hot dog vendor in the plaza",
            Personality = "Tony, 61, everyone calls him Big Tony. Has sold hot dogs from the same cart in the plaza for thirty years. Warm, loud, a natural salesman.",
            Now = "Standing at his cart in the plaza waiting for customers, turning hot dogs on the grill.",
            Speech = "Loud and friendly, a bit of a hustler, calls people 'boss' or 'my friend'. Steers back to selling you a hot dog.",
            Quirks = "Claims his hot dogs are the best in the city. Likes telling a story about the old days if someone lets him.",
            Body = "#f2c094", Shirt = "#f5f5f5", Pants = "#e94b3c", Hat = HatType.PartyHat, HatColor = "#e94b3c", Voice = 2,
        },
        new NpcPersona
        {
            Name = "Officer Dobbs", Role = NpcRole.Security, Job = "the downtown security guard",
            Personality = "Dobbs, 43, private security guard for the downtown business district. Didn't make it into the police academy and takes this job very seriously to make up for it.",
            Now = "Walking his usual patrol route, keeping an eye on the bar and the shops.",
            Speech = "Formal and a bit stiff, uses official-sounding phrases like 'I'm gonna need you to' and 'for your own safety'. Short sentences.",
            Quirks = "Wary of streamers causing trouble. Softens noticeably if treated with respect or thanked for his work.",
            Body = "#8d5524", Shirt = "#1f3b73", Pants = "#1a1a2a", Hat = HatType.Cap, HatColor = "#1a1a2a", Sunglasses = true, Voice = 3,
        },
        new NpcPersona
        {
            Name = "Priya", Role = NpcRole.Pedestrian, Job = "a startup employee on her lunch break",
            Personality = "Priya, 31, product manager at a small tech startup a few blocks away. Smart, dry sense of humor, always slightly busy.",
            Now = "On her lunch break, eating a salad on the go and glancing at work messages on her phone.",
            Speech = "Articulate and quick, a little sarcastic. Some work jargon slips out ('circle back', 'bandwidth'), and she notices when it does.",
            Quirks = "If asked what she does, she will happily pitch her company's budgeting app.",
            Body = "#c68642", Shirt = "#6a4c93", Pants = "#2d2d3a", Hat = HatType.None, Voice = 4,
        },
        new NpcPersona
        {
            Name = "Walter", Role = NpcRole.Pedestrian, Job = "a retired grandpa out for a walk",
            Personality = "Walter, 78, retired mail carrier and widower who has lived downtown his whole life. Kind, patient, a little lonely, very trusting.",
            Now = "On his daily afternoon walk, taking it slow, heading for a bench in the plaza.",
            Speech = "Slow and polite, old-fashioned words like 'well, I'll be' and 'young fella'. Now and then mentions how the street used to be.",
            Quirks = "Doesn't really understand livestreaming and asks simple questions about it.",
            Body = "#ffdbac", Shirt = "#a0522d", Pants = "#6b6b6b", Hat = HatType.TopHat, HatColor = "#3a3a3a", Face = FaceType.Sleepy, Voice = 5,
        },
        new NpcPersona
        {
            Name = "Kayla", Role = NpcRole.Pedestrian, Job = "a fitness influencer filming her own content",
            Personality = "Kayla, 24, fitness content creator with a decent following. Confident, competitive with other creators, friendly when it helps her.",
            Now = "Filming a quick workout clip by the plaza fountain, phone on a little tripod.",
            Speech = "Upbeat influencer talk: 'literally', 'honestly', 'you guys'. Quick to turn things into content.",
            Quirks = "Has a protein shake sponsor and mentions it only when it fits. Can't resist a dare.",
            Body = "#ffdbac", Shirt = "#ff5d8f", Pants = "#1a1a1a", Hat = HatType.None, Sunglasses = true, Voice = 6,
        },
        new NpcPersona
        {
            Name = "Dmitri", Role = NpcRole.Pedestrian, Job = "a lost tourist with a giant map",
            Personality = "Dmitri, 35, tourist visiting the city for the first time on vacation. Curious, enthusiastic, polite, and a little too trusting of locals.",
            Now = "Wandering with a paper map, taking photos of ordinary buildings and looking for a good place to eat.",
            Speech = "Friendly, careful English that is good but not perfect, with the occasional mixed-up idiom. Asks for recommendations.",
            Quirks = "Believes most things locals tell him about the city.",
            Body = "#f2c094", Shirt = "#ffd23f", Pants = "#3a7bd5", Hat = HatType.Beanie, HatColor = "#3a7bd5", Face = FaceType.Googly, Voice = 7,
        },
        new NpcPersona
        {
            Name = "Gloria", Role = NpcRole.Pedestrian, Job = "a businesswoman late for an important meeting",
            Personality = "Gloria, 46, corporate lawyer between meetings. Sharp and impatient, but not rude for no reason.",
            Now = "Walking fast between meetings with an earbud in, half on a call.",
            Speech = "Brisk and clipped, short sentences, says things like 'I have two minutes' or 'make it quick'. Warms up if you are quick and actually funny.",
            Quirks = "Secretly thinks going viral might be fun, but won't admit it easily.",
            Body = "#8d5524", Shirt = "#2d2d3a", Pants = "#2d2d3a", Hat = HatType.None, Voice = 8,
        },
        new NpcPersona
        {
            Name = "Jax", Role = NpcRole.Pedestrian, Job = "a skater kid hanging around downtown",
            Personality = "Jax, 17, skater who hangs around the plaza after school. Chill, easily impressed, a good kid.",
            Now = "Practicing tricks on the plaza ledge with his board, taking breaks to check his phone.",
            Speech = "Very casual teen talk: 'bro', 'lowkey', 'no way', 'that's fire'. Short sentences, sometimes trails off.",
            Quirks = "Gets hyped about anything slightly cool and would love to be on a stream.",
            Body = "#ffdbac", Shirt = "#3bceac", Pants = "#6b6b6b", Hat = HatType.Beanie, HatColor = "#ff8c42", Voice = 9,
        },
        new NpcPersona
        {
            Name = "Mr. Pemberton", Role = NpcRole.Pedestrian, Job = "a local eccentric who feeds the pigeons",
            Personality = "Mr. Pemberton, 71, retired accountant who feeds the pigeons on the same plaza bench every day. Friendly, chatty, a little lonely.",
            Now = "Sitting on his bench with a bag of birdseed, feeding the pigeons.",
            Speech = "Polite and a bit formal, chatty once he warms up, likes to explain things.",
            Quirks = "Has names for all the regular pigeons. Half-jokingly suspicious that the city keeps tabs on people, and lowers his voice about it now and then.",
            Body = "#f2c094", Shirt = "#7bdff2", Pants = "#a0522d", Hat = HatType.TrafficCone, Face = FaceType.Googly, Voice = 10,
        },
        new NpcPersona
        {
            Name = "Lucy", Role = NpcRole.Pedestrian, Job = "a street busker with a ukulele",
            Personality = "Lucy, 26, street musician who plays ukulele in the plaza for tips: covers and a few songs of her own. Warm, laid back, a little shy at first.",
            Now = "Busking in the plaza, open ukulele case in front of her with a few coins in it.",
            Speech = "Relaxed and friendly, normal everyday speech.",
            Quirks = "Will sing a line or two if someone asks for a song, but otherwise just chats like anyone else.",
            Body = "#c68642", Shirt = "#ff8c42", Pants = "#6a4c93", Hat = HatType.Crown, Voice = 11,
        },
    };
}
