using ForensicGraph.Domain.Persons;

namespace ForensicGraph.Tests.Domain;

public class PersonAssociationTests
{
    private static readonly DateTime NowUtc = new(2026, 4, 12, 14, 51, 0, DateTimeKind.Utc);
    private static readonly Guid Low = Guid.Parse("10000000-0000-0000-0000-000000000000");
    private static readonly Guid High = Guid.Parse("f0000000-0000-0000-0000-000000000000");

    [Fact]
    public void Create_stores_the_pair_in_the_same_order_whichever_side_is_given_first()
    {
        var forward = PersonAssociation.Create(Low, High, AssociationType.Friend, 3, null, NowUtc);
        var backward = PersonAssociation.Create(High, Low, AssociationType.Friend, 3, null, NowUtc);

        Assert.Equal((Low, High), (forward.PersonAId, forward.PersonBId));
        Assert.Equal((Low, High), (backward.PersonAId, backward.PersonBId));
        Assert.Equal(High, backward.OtherThan(Low));
        Assert.Equal(Low, backward.OtherThan(High));
    }

    [Fact]
    public void Create_with_the_same_person_twice_throws()
    {
        Assert.Throws<ArgumentException>(() =>
            PersonAssociation.Create(Low, Low, AssociationType.Friend, 3, null, NowUtc));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public void Create_with_confidence_out_of_range_throws(int confidence)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PersonAssociation.Create(Low, High, AssociationType.Friend, confidence, null, NowUtc));
    }

    [Fact]
    public void Create_with_note_too_long_throws()
    {
        var note = new string('n', PersonAssociation.NoteMaxLength + 1);

        Assert.Throws<ArgumentException>(() =>
            PersonAssociation.Create(Low, High, AssociationType.Friend, 3, note, NowUtc));
    }

    [Fact]
    public void Update_changes_details_and_keeps_creation_time()
    {
        var association = PersonAssociation.Create(Low, High, AssociationType.Friend, 2, "  met at work ", NowUtc);
        Assert.Equal("met at work", association.Note);

        var later = NowUtc.AddHours(1);
        association.Update(AssociationType.Accomplice, 5, "   ", later);

        Assert.Equal(AssociationType.Accomplice, association.Type);
        Assert.Equal(5, association.Confidence);
        Assert.Null(association.Note);
        Assert.Equal(NowUtc, association.CreatedAt);
        Assert.Equal(later, association.UpdatedAt);
    }
}
