namespace ForensicGraph.DataGenerator;

/// <summary>
/// Vocabularies of the event chains (<see cref="ChainScenario"/>) and their decoys. Chains
/// and decoys draw from the same lists, so a car, an item or a café alone does not tell
/// whether an event belongs to a chain: what links a chain is that the same, often rare,
/// combination comes back.
/// </summary>
internal static class ChainCatalog
{
    /// <summary>Make and model with body type, weighted roughly by how common they are.</summary>
    public static readonly WeightedPicker<(string Model, string Body)> Cars = new(
    [
        (("Škoda Octavia", "estate"), 14), (("Volkswagen Golf", "hatchback"), 12), (("Škoda Fabia", "hatchback"), 10),
        (("Toyota Corolla", "saloon"), 8), (("Ford Focus", "hatchback"), 8), (("Volkswagen Passat", "estate"), 6),
        (("Honda Civic", "hatchback"), 6), (("Renault Clio", "hatchback"), 6), (("Opel Astra", "hatchback"), 6),
        (("Hyundai i30", "hatchback"), 5), (("BMW 3 Series", "saloon"), 5), (("Dacia Duster", "SUV"), 5),
        (("Kia Sportage", "SUV"), 5), (("Audi A4", "estate"), 4), (("Mercedes-Benz Sprinter", "van"), 3),
    ]);

    public static readonly WeightedPicker<string> Colours = new(
    [
        ("grey", 22), ("black", 20), ("white", 18), ("silver", 15), ("dark blue", 10), ("red", 8), ("green", 4),
        ("beige", 3),
    ]);

    /// <summary>What an owner or a witness may remember about a car.</summary>
    public static readonly string[] CarDetails =
    [
        "a dent in the rear left door", "a black roof box", "a cracked windscreen", "tinted rear windows",
        "a missing front hubcap", "a dealer sticker on the rear window", "a tow bar", "a scratched front bumper",
        "aftermarket alloy wheels", "a roof rack",
    ];

    public static readonly int[] SpeedLimits = [30, 50, 50, 50, 70, 80, 90];

    public static readonly string[] Shops =
        ["clothing store", "electronics shop", "jewellery shop", "phone shop", "pharmacy", "sports shop"];

    /// <summary>Items that can be recognised again; a mark makes them unique.</summary>
    public static readonly (string Item, bool Engraving)[] DistinctiveItems =
    [
        ("silver MacBook Pro 14", false), ("gold Rolex Submariner watch", false),
        ("Canon EOS R6 camera with a 24-105 mm lens", false), ("PlayStation 5 console", false),
        ("vintage Omega Seamaster watch", true), ("DJI Mini 3 drone", false),
        ("Fender Stratocaster guitar in sunburst finish", false), ("gold necklace with a sapphire pendant", true),
        ("Bose QuietComfort headphones", false), ("silver cigarette case", true),
    ];

    public static readonly string[] CommonItems =
        ["cash", "jewellery", "a laptop", "a television", "a bicycle", "perfume", "a games console", "a tablet"];

    /// <summary>Places with public Wi-Fi.</summary>
    public static readonly string[] Venues =
    [
        "Starbucks", "Costa Coffee", "McDonald's", "the public library", "the main railway station",
        "a shopping centre food court", "Café Central",
    ];

    public static readonly string[] Phones = ["iPhone 13", "iPhone 14", "iPhone 15", "iPhone 15 Pro"];

    public static readonly Dictionary<string, (string[] Banks, string Currency, int Min, int Max)> Banking = new()
    {
        ["CZ"] = (["Česká spořitelna", "Komerční banka", "ČSOB", "Raiffeisenbank"], "CZK", 5_000, 90_000),
        ["DE"] = (["Sparkasse", "Deutsche Bank", "Commerzbank"], "EUR", 200, 4_000),
        ["AT"] = (["Erste Bank", "Bank Austria", "Raiffeisen"], "EUR", 200, 4_000),
        ["PL"] = (["PKO BP", "Bank Pekao", "mBank"], "PLN", 800, 15_000),
        ["UA"] = (["PrivatBank", "Oschadbank", "Raiffeisen Bank Aval"], "UAH", 5_000, 80_000),
    };

    /// <summary>How a pensioner was talked into handing over money.</summary>
    public static readonly string[] ScamPretexts =
    [
        "posing as a bank security officer who warned of a digital attack on her savings",
        "posing as a police officer who said her account had been hacked",
        "claiming that her grandson had caused an accident and needed money for a lawyer",
        "posing as a bank employee who offered to keep her capital safe from online fraud",
    ];

    /// <summary>Harassment that is not done from public Wi-Fi.</summary>
    public static readonly string[] OrdinaryHarassment =
    [
        "A woman reported repeated threatening messages from her former partner.",
        "A man reported that a neighbour keeps following him and photographing his flat.",
        "A woman reported abusive comments and fake profiles using her photos on social media.",
        "A student reported anonymous messages threatening to publish private photos.",
    ];

    public static readonly string[] VehicleTheftTitles = ["Car stolen from a street", "Car stolen from a residential car park"];
    public static readonly string[] HarassmentTitles = ["Stalking and threatening messages", "Doxing complaint", "Online harassment reported"];
}
