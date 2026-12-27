namespace ForensicGraph.Domain.CrimeEvents;

/// <summary>
/// Category of a <see cref="CrimeEvent"/>. Stored as its integer value, so existing
/// numbers must not change; add new categories at the end.
/// </summary>
public enum EventType
{
    Theft = 1,
    Burglary = 2,
    Robbery = 3,
    Assault = 4,
    DrugOffense = 5,
    Fraud = 6,
    Vandalism = 7,
    PublicDisorder = 8,
    Homicide = 9,
    Other = 10,

    /// <summary>Speeding, illegal parking or another traffic violation, often recorded by a camera.</summary>
    TrafficOffense = 11,

    VehicleTheft = 12,

    /// <summary>Stalking, threatening messages, doxing and other harassment, also online.</summary>
    Harassment = 13,
}
