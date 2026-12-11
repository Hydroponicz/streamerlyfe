namespace StreamerLyfe;

/// <summary>
/// Every gameplay number in one place. These are first-pass placeholder values for the gray-box;
/// expect to tune them after playtests.
/// </summary>
public static class Tuning
{
    // Player movement
    public const float WalkSpeed = 4.2f;
    public const float SprintSpeed = 6.8f;
    public const float JumpVelocity = 5.0f;
    public const float Gravity = 14f;

    // Selfie stick. The mouse swings the stick around you; the body follows once the stick is swung
    // past StickFreeYaw, and is dragged along at StickMaxYaw. The phone lags behind on a spring.
    public const float StickLengthDefault = 1.3f;
    public const float StickLengthMin = 0.6f;
    public const float StickLengthMax = 1.7f;
    public const float StickLengthStep = 0.1f;   // per mouse wheel notch
    public const float StickFreeYawDeg = 25f;
    public const float StickMaxYawDeg = 70f;
    public const float StickBodyFollow = 4f;     // how fast the body turns toward a swung-out stick
    public const float StickSpring = 75f;        // stiffness of the stick's swing (higher = less lag)
    public const float StickDamping = 0.55f;     // 1 = no overshoot, lower = more wobble when it settles
    public const float StickRaisedPitch = 0.8f;  // radians up when the stick is held high
    public const float StickShake = 0.007f;      // hand shake in radians at wobble 100%
    public const float ShoveRange = 1.6f;
    public const float ShoveCooldown = 0.8f;
    public const float ShovePropSpeed = 5f;       // velocity change applied to a shoved prop (m/s)
    public const float ShovePlayerKnockback = 9f;
    public const float ShoveNpcKnockback = 6f;
    public const float TalkRange = 4.0f;

    // Audience model (host simulated, once per second)
    public const float BaseViewers = 15f;
    public const float ViewersPerFollower = 0.08f;
    public const float ViewerLerpPerSec = 0.2f;
    public const float FollowRate = 0.02f;        // followers gained per viewer per second at hype 0.75
    public const float HypeOffset = 0.25f;        // hype below -0.25 loses followers
    public const float HypeDecayPerSec = 0.04f;
    public const float CollabRange = 6f;
    public const float CollabViewerMult = 1.2f;

    // Direct engagement bumps
    public const float HavocFollowerBonus = 6f;
    public const float PlayerShoveBonus = 4f;
    public const float PlayerShovedPenalty = 2f;
    public static readonly int[] ChallengeRewards = { 400, 200, 100, 50 };

    // Security / consequences
    public const float HeatDecayPerSec = 0.12f;
    public const float HeatChaseThreshold = 3f;
    public const float HeatShoveNpc = 1.5f;
    public const float HeatNearSecurityBonus = 1f;
    public const float SecurityAwarenessRange = 14f;
    public const float SecurityWalkSpeed = 2.2f;
    public const float SecurityChaseSpeed = 6.2f;
    public const float SecurityCatchRange = 1.5f;
    public const float EjectStunSeconds = 4f;
    public const int StrikesForBan = 3;
    public const float StreamBanSeconds = 45f;
    public const float BanFollowerPenalty = 0.10f;

    // NPC memory
    public const float GrudgeShove = 0.5f;
    public const float GrudgeNearbyHavoc = 0.15f;
    public const float GrudgeHostileThreshold = 0.6f;
    public const float GrudgeDecayPerSec = 0.004f;
    public const int MaxNpcMemories = 8;

    // Challenges
    public const float ChallengeFirstDelay = 45f;
    public const float ChallengeInterval = 60f;
    public const float ChallengeVoteSeconds = 30f;
    public const float ChallengeActiveSeconds = 180f;
    public const int ChallengeVoteOptions = 3;
    public const float JudgeMinInterval = 8f;
    public const float JudgeMinConfidence = 0.6f;
}
