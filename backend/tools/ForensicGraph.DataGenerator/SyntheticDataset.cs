using ForensicGraph.Domain.CrimeEvents;
using ForensicGraph.Domain.Locations;
using ForensicGraph.Domain.Persons;

namespace ForensicGraph.DataGenerator;

/// <summary>Everything one generator run produces, in insertion order.</summary>
public sealed record SyntheticDataset(
    IReadOnlyList<Person> Persons,
    IReadOnlyList<Location> Locations,
    IReadOnlyList<CrimeEvent> Events,
    IReadOnlyList<EventPerson> Participants,
    IReadOnlyList<EventLink> Links,
    IReadOnlyList<PersonAssociation> Associations,
    GroundTruth Truth);
