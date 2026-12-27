using ForensicGraph.Domain.Persons;

namespace ForensicGraph.Tests.Domain;

public sealed class DismissedSuggestionTests
{
    private static readonly DateTime Now = new(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Low = new("00000000-0000-0000-0000-000000000001");
    private static readonly Guid High = new("00000000-0000-0000-0000-000000000002");

    [Fact]
    public void Stores_the_pair_in_the_same_order_as_associations()
    {
        var d = DismissedSuggestion.Create(High, Low, "  Different person.  ", " analyst@forensic.local ", Now);

        Assert.Equal(Low, d.PersonAId);
        Assert.Equal(High, d.PersonBId);
        Assert.Equal("Different person.", d.Reason);
        Assert.Equal("analyst@forensic.local", d.DismissedBy);
        Assert.Equal(Now, d.DismissedAt);
    }

    [Fact]
    public void Blank_reason_is_stored_as_null()
    {
        Assert.Null(DismissedSuggestion.Create(Low, High, "   ", "analyst", Now).Reason);
    }

    [Fact]
    public void Rejects_invalid_input()
    {
        Assert.Throws<ArgumentException>(() => DismissedSuggestion.Create(Low, Low, null, "analyst", Now));
        Assert.Throws<ArgumentException>(() => DismissedSuggestion.Create(Guid.Empty, High, null, "analyst", Now));
        Assert.Throws<ArgumentException>(() => DismissedSuggestion.Create(Low, High, null, " ", Now));
        Assert.Throws<ArgumentException>(() =>
            DismissedSuggestion.Create(Low, High, new string('x', DismissedSuggestion.ReasonMaxLength + 1), "analyst", Now));
        Assert.Throws<ArgumentException>(() =>
            DismissedSuggestion.Create(Low, High, null, "analyst", DateTime.SpecifyKind(Now, DateTimeKind.Unspecified)));
    }
}
