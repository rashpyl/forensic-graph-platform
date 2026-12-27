using ForensicGraph.Domain.CrimeEvents;
using ForensicGraph.Domain.Persons;

namespace ForensicGraph.DataGenerator;

internal enum Culture
{
    Czech,
    Ukrainian,
    German,
    Polish,
}

internal sealed record City(
    string Name,
    string Country,
    double Latitude,
    double Longitude,
    double RadiusDegrees,
    string PhonePrefix,
    Culture Culture,
    TimeZoneInfo TimeZone,
    string[] Streets);

/// <summary>Fixed vocabularies and weights the generator draws from.</summary>
internal static class Catalog
{
    private static readonly TimeZoneInfo Prague = Zone("Europe/Prague");
    private static readonly TimeZoneInfo Kyiv = Zone("Europe/Kyiv", "Europe/Kiev");
    private static readonly TimeZoneInfo Berlin = Zone("Europe/Berlin");
    private static readonly TimeZoneInfo Vienna = Zone("Europe/Vienna");
    private static readonly TimeZoneInfo Warsaw = Zone("Europe/Warsaw");

    public static readonly City[] Cities =
    [
        new("Prague", "CZ", 50.0755, 14.4378, 0.05, "+420", Culture.Czech, Prague,
            ["Vodičkova", "Národní", "Karlova", "Žitná", "Vinohradská", "Na Příkopě", "Spálená", "Korunní"]),
        new("Brno", "CZ", 49.1951, 16.6068, 0.04, "+420", Culture.Czech, Prague,
            ["Masarykova", "Česká", "Kounicova", "Lidická", "Údolní", "Cejl", "Křenová", "Veveří"]),
        new("Kyiv", "UA", 50.4501, 30.5234, 0.08, "+380", Culture.Ukrainian, Kyiv,
            ["Khreshchatyk", "Volodymyrska", "Saksahanskoho", "Velyka Vasylkivska", "Antonovycha", "Lva Tolstoho"]),
        new("Lviv", "UA", 49.8397, 24.0297, 0.05, "+380", Culture.Ukrainian, Kyiv,
            ["Svobody Avenue", "Horodotska", "Zelena", "Shevchenka", "Doroshenka", "Franka", "Stryiska"]),
        new("Berlin", "DE", 52.5200, 13.4050, 0.08, "+49", Culture.German, Berlin,
            ["Friedrichstraße", "Torstraße", "Kantstraße", "Sonnenallee", "Oranienstraße", "Hermannstraße"]),
        new("Vienna", "AT", 48.2082, 16.3738, 0.05, "+43", Culture.German, Vienna,
            ["Mariahilfer Straße", "Favoritenstraße", "Praterstraße", "Thaliastraße", "Währinger Straße"]),
        new("Warsaw", "PL", 52.2297, 21.0122, 0.07, "+48", Culture.Polish, Warsaw,
            ["Marszałkowska", "Nowy Świat", "Puławska", "Grójecka", "Targowa", "Złota", "Mokotowska"]),
        new("Kraków", "PL", 50.0647, 19.9450, 0.04, "+48", Culture.Polish, Warsaw,
            ["Floriańska", "Grodzka", "Długa", "Karmelicka", "Starowiślna", "Dietla", "Wielicka"]),
    ];

    public static readonly string[] Countries = ["CZ", "UA", "DE", "AT", "PL"];

    public static readonly Dictionary<Culture, (string[] First, string[] Last)> Names = new()
    {
        [Culture.Czech] = (
            ["Jan", "Petr", "Tomáš", "Lukáš", "Martin", "Jakub", "Ondřej", "Eva", "Jana", "Petra", "Lucie", "Tereza"],
            ["Novák", "Svoboda", "Dvořák", "Černý", "Procházka", "Kučera", "Veselý", "Horák", "Němec", "Pokorný", "Král"]),
        [Culture.Ukrainian] = (
            ["Oleksandr", "Andrii", "Serhii", "Dmytro", "Bohdan", "Taras", "Olena", "Iryna", "Natalia", "Oksana", "Sofiia"],
            ["Melnyk", "Shevchenko", "Kovalenko", "Bondarenko", "Tkachenko", "Kravchenko", "Boiko", "Moroz", "Lysenko"]),
        [Culture.German] = (
            ["Lukas", "Felix", "Jonas", "Paul", "Stefan", "Thomas", "Anna", "Laura", "Julia", "Sarah", "Sabine"],
            ["Müller", "Schmidt", "Schneider", "Fischer", "Weber", "Meyer", "Wagner", "Becker", "Gruber", "Huber"]),
        [Culture.Polish] = (
            ["Piotr", "Krzysztof", "Tomasz", "Paweł", "Marcin", "Michał", "Anna", "Katarzyna", "Agnieszka", "Ewa"],
            ["Nowak", "Kowalski", "Wiśniewski", "Wójcik", "Kamiński", "Lewandowski", "Zieliński", "Woźniak", "Mazur"]),
    };

    public static readonly string[] Builds = ["slim build", "medium build", "heavy build", "athletic build"];

    public static readonly WeightedPicker<EventType> EventTypes = new(
    [
        (EventType.Theft, 25), (EventType.Burglary, 12), (EventType.Robbery, 8), (EventType.Assault, 12),
        (EventType.DrugOffense, 10), (EventType.Fraud, 10), (EventType.Vandalism, 9),
        (EventType.PublicDisorder, 9), (EventType.Homicide, 1), (EventType.Other, 4),
    ]);

    /// <summary>What crews specialise in.</summary>
    public static readonly WeightedPicker<EventType> CrewTypes = new(
    [
        (EventType.Burglary, 30), (EventType.Theft, 25), (EventType.Robbery, 15),
        (EventType.DrugOffense, 15), (EventType.Fraud, 15),
    ]);

    /// <summary>How investigators label an association inside a crew.</summary>
    public static readonly WeightedPicker<AssociationType> CrewAssociations = new(
    [
        (AssociationType.Accomplice, 0.55), (AssociationType.Friend, 0.15), (AssociationType.PhoneContact, 0.15),
        (AssociationType.Family, 0.10), (AssociationType.BusinessContact, 0.05),
    ]);

    /// <summary>Associations that have nothing to do with a crew: the noise.</summary>
    public static readonly WeightedPicker<AssociationType> BackgroundAssociations = new(
    [
        (AssociationType.Family, 0.30), (AssociationType.Friend, 0.30), (AssociationType.PhoneContact, 0.25),
        (AssociationType.BusinessContact, 0.10), (AssociationType.Partner, 0.05),
    ]);

    /// <summary>Notes on recorded associations, as an investigator would write them. Other types get none.</summary>
    public static readonly Dictionary<AssociationType, string[]> AssociationNotes = new()
    {
        [AssociationType.Family] = ["Siblings", "Cousins"],
        [AssociationType.Friend] = ["Known from school", "Seen together regularly"],
        [AssociationType.PhoneContact] = ["Frequent calls in phone records"],
        [AssociationType.Accomplice] = ["Acted together in earlier incidents"],
        [AssociationType.BusinessContact] = ["Business dealings"],
    };

    public static readonly WeightedPicker<EventRole> BystanderRoles = new(
    [
        (EventRole.Victim, 0.5), (EventRole.Witness, 0.3), (EventRole.Reporter, 0.2),
    ]);

    /// <summary>Relative crime rate by <see cref="DayOfWeek"/> (Sunday first): busier at the weekend.</summary>
    public static readonly double[] WeekdayWeights = [0.9, 0.85, 0.85, 0.9, 0.95, 1.25, 1.3];

    /// <summary>Relative crime rate by hour of day: quiet in the early morning, busy in the evening.</summary>
    public static readonly WeightedPicker<int> Hours = new(
        new double[]
        {
            3.0, 2.5, 2.0, 1.5, 1.0, 0.8, 0.8, 1.0, 1.3, 1.5, 1.6, 1.7,
            1.8, 1.8, 1.9, 2.0, 2.2, 2.5, 2.8, 3.0, 3.2, 3.4, 3.5, 3.3,
        }.Select((weight, hour) => (hour, weight)));

    public static readonly Dictionary<EventType, (int Min, int Max)> Severity = new()
    {
        [EventType.Theft] = (1, 3),
        [EventType.Burglary] = (2, 4),
        [EventType.Robbery] = (3, 5),
        [EventType.Assault] = (2, 5),
        [EventType.DrugOffense] = (2, 4),
        [EventType.Fraud] = (1, 4),
        [EventType.Vandalism] = (1, 2),
        [EventType.PublicDisorder] = (1, 3),
        [EventType.Homicide] = (5, 5),
        [EventType.Other] = (1, 3),
        [EventType.TrafficOffense] = (1, 2),
        [EventType.VehicleTheft] = (2, 3),
        [EventType.Harassment] = (2, 4),
    };

    public static readonly Dictionary<EventType, string[]> Titles = new()
    {
        [EventType.Theft] = ["Pickpocketing on public transport", "Bicycle theft", "Shoplifting reported", "Theft from a parked car"],
        [EventType.Burglary] = ["Apartment burglary", "Break-in at a shop", "Burglary of a garage", "Office break-in"],
        [EventType.Robbery] = ["Street robbery", "Robbery at a convenience store", "Armed robbery of a courier"],
        [EventType.Assault] = ["Assault outside a bar", "Fight at a tram stop", "Assault in a park"],
        [EventType.DrugOffense] = ["Drug dealing observed", "Drug possession arrest", "Suspected drug stash found"],
        [EventType.Fraud] = ["Card skimming at an ATM", "Phone scam targeting a pensioner", "Online purchase fraud"],
        [EventType.Vandalism] = ["Graffiti on a public building", "Car windows smashed", "Damaged bus shelter"],
        [EventType.PublicDisorder] = ["Disturbance at a night club", "Noise and fighting in the street", "Disorder at a football match"],
        [EventType.Homicide] = ["Body found in an apartment", "Fatal stabbing"],
        [EventType.Other] = ["Suspicious person reported", "Abandoned vehicle", "Trespassing on a construction site"],
        [EventType.TrafficOffense] = ["Speeding recorded by a traffic camera", "Illegal parking", "Red light violation"],
        [EventType.VehicleTheft] = ChainCatalog.VehicleTheftTitles,
        [EventType.Harassment] = ChainCatalog.HarassmentTitles,
    };

    /// <summary>Description templates; <c>{street}</c>, <c>{city}</c> and <c>{time}</c> are filled in.</summary>
    public static readonly Dictionary<EventType, string[]> Descriptions = new()
    {
        [EventType.Theft] =
        [
            "Victim reported a missing wallet after travelling along {street} in {city} at about {time}.",
            "Items were taken from an unattended bag on {street}, {city}. Reported around {time}.",
        ],
        [EventType.Burglary] =
        [
            "Entry was forced through a back door on {street}, {city}. Discovered at about {time}; electronics and cash missing.",
            "Lock of the front door on {street} was drilled. Neighbours in {city} heard noise around {time}.",
        ],
        [EventType.Robbery] =
        [
            "Two or more offenders threatened the victim on {street}, {city}, at about {time} and took a phone and cash.",
            "Store on {street} in {city} was robbed at {time}; the offenders left on foot.",
        ],
        [EventType.Assault] =
        [
            "Victim was punched and kicked on {street}, {city}, at about {time}. Treated by paramedics.",
            "A quarrel on {street} turned into a fight at around {time}. One person injured, {city} patrol attended.",
        ],
        [EventType.DrugOffense] =
        [
            "Patrol observed small packages being handed over on {street}, {city}, at about {time}.",
            "Search near {street} in {city} at {time} found packaged substances and cash.",
        ],
        [EventType.Fraud] =
        [
            "A skimming device was found on a cash machine on {street}, {city}. Reported at {time}.",
            "Victim from {street}, {city}, paid for goods that never arrived. Report filed at {time}.",
        ],
        [EventType.Vandalism] =
        [
            "Property on {street}, {city}, was damaged during the night; noticed at about {time}.",
            "Several cars parked on {street} in {city} were damaged around {time}.",
        ],
        [EventType.PublicDisorder] =
        [
            "A group caused a disturbance on {street}, {city}, at about {time}. Patrol dispersed it.",
            "Residents of {street} in {city} complained about shouting and fighting at {time}.",
        ],
        [EventType.Homicide] =
        [
            "A person was found dead on {street}, {city}, at about {time}. Signs of violence.",
        ],
        [EventType.Other] =
        [
            "Report from {street}, {city}, at about {time}; patrol checked the area.",
            "Caller from {street} in {city} reported unusual activity at {time}.",
        ],

        // The three types below come only from event chains and their decoys, which write
        // their own descriptions (DatasetGenerator.Chains.cs); these are fallbacks.
        [EventType.TrafficOffense] = ["Traffic offence recorded on {street}, {city}, at {time}."],
        [EventType.VehicleTheft] = ["A car was reported stolen from {street}, {city}, at about {time}."],
        [EventType.Harassment] = ["A person from {city} reported being harassed; report filed at {time}."],
    };

    /// <summary>Appended to events of a series, as an investigator would note it.</summary>
    public static readonly string[] SeriesNotes =
    [
        "The method matches earlier incidents nearby.",
        "Similar incidents were reported in this area recently.",
        "Same tools and approach as in previous cases.",
    ];

    /// <summary>The first of the IANA ids the system knows; older time zone data only has <c>Europe/Kiev</c>.</summary>
    private static TimeZoneInfo Zone(params string[] ids)
    {
        foreach (var id in ids)
        {
            if (TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone))
            {
                return zone;
            }
        }

        throw new TimeZoneNotFoundException($"Time zone {ids[0]} is not available on this system.");
    }
}
