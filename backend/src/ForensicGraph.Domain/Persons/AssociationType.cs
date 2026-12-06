namespace ForensicGraph.Domain.Persons;

/// <summary>
/// Kind of relationship recorded by a <see cref="PersonAssociation"/>. Stored as its
/// integer value, so existing numbers must not change.
/// </summary>
public enum AssociationType
{
    Family = 1,
    Partner = 2,
    Friend = 3,
    Accomplice = 4,
    BusinessContact = 5,
    PhoneContact = 6,
    Other = 7,
}
