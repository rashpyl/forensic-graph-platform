using ForensicGraph.Domain.CrimeEvents;
using ForensicGraph.Domain.Locations;

namespace ForensicGraph.Tests.Domain;

public class CrimeEventTests
{
    private static readonly DateTime NowUtc = new(2026, 4, 12, 14, 51, 0, DateTimeKind.Utc);
    private static readonly DateTime OccurredUtc = new(2026, 4, 10, 9, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Create_WithValidArguments_SetsAllProperties()
    {
        var id = Guid.NewGuid();

        var evt = CrimeEvent.Create(
            id,
            title: "Robbery at Main St.",
            eventType: EventType.Robbery,
            description: "Armed robbery reported at 09:00.",
            address: "Main St. 42, Prague",
            occurredAt: OccurredUtc,
            severity: 3,
            latitude: 50.0755,
            longitude: 14.4378,
            nowUtc: NowUtc);

        Assert.Equal(id, evt.Id);
        Assert.Equal("Robbery at Main St.", evt.Title);
        Assert.Equal(EventType.Robbery, evt.EventType);
        Assert.Equal("Armed robbery reported at 09:00.", evt.Description);
        Assert.Equal("Main St. 42, Prague", evt.Address);
        Assert.Equal(OccurredUtc, evt.OccurredAt);
        Assert.Equal(DateTimeKind.Utc, evt.OccurredAt.Kind);
        Assert.Equal(3, evt.Severity);
        Assert.Equal(50.0755, evt.Latitude);
        Assert.Equal(14.4378, evt.Longitude);
        Assert.Equal(NowUtc, evt.CreatedAt);
        Assert.Equal(NowUtc, evt.UpdatedAt);
        Assert.Empty(evt.Persons);
        Assert.Empty(evt.OutgoingLinks);
    }

    [Fact]
    public void Create_WithoutAddress_StoresNull()
    {
        var evt = CrimeEvent.Create(
            Guid.NewGuid(), "Title", EventType.Other, null, address: null,
            OccurredUtc, 1, null, null, NowUtc);

        Assert.Null(evt.Address);
    }

    [Fact]
    public void Create_WithBlankAddress_NormalizesToNull()
    {
        var evt = CrimeEvent.Create(
            Guid.NewGuid(), "Title", EventType.Other, null, address: "   ",
            OccurredUtc, 1, null, null, NowUtc);

        Assert.Null(evt.Address);
    }

    [Fact]
    public void Create_WithAddressTooLong_Throws()
    {
        var tooLong = new string('a', CrimeEvent.AddressMaxLength + 1);

        Assert.Throws<ArgumentException>(() => CrimeEvent.Create(
            Guid.NewGuid(), "Title", EventType.Other, null, address: tooLong,
            OccurredUtc, 1, null, null, NowUtc));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithEmptyTitle_Throws(string title)
    {
        Assert.Throws<ArgumentException>(() => CrimeEvent.Create(
            Guid.NewGuid(), title, EventType.Other, null, null, OccurredUtc, 1, null, null, NowUtc));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    [InlineData(-1)]
    public void Create_WithSeverityOutOfRange_Throws(int severity)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CrimeEvent.Create(
            Guid.NewGuid(), "Title", EventType.Other, null, null, OccurredUtc, severity, null, null, NowUtc));
    }

    [Fact]
    public void Create_WithLatitudeButNoLongitude_Throws()
    {
        Assert.Throws<ArgumentException>(() => CrimeEvent.Create(
            Guid.NewGuid(), "Title", EventType.Other, null, null, OccurredUtc, 3, latitude: 50.0, longitude: null, NowUtc));
    }

    [Fact]
    public void Create_WithLongitudeButNoLatitude_Throws()
    {
        Assert.Throws<ArgumentException>(() => CrimeEvent.Create(
            Guid.NewGuid(), "Title", EventType.Other, null, null, OccurredUtc, 3, latitude: null, longitude: 14.0, NowUtc));
    }

    [Fact]
    public void Create_WithNonUtcOccurredAt_Throws()
    {
        var unspecified = DateTime.SpecifyKind(OccurredUtc, DateTimeKind.Unspecified);

        Assert.Throws<ArgumentException>(() => CrimeEvent.Create(
            Guid.NewGuid(), "Title", EventType.Other, null, null, unspecified, 3, null, null, NowUtc));
    }

    [Fact]
    public void Update_WithValidArguments_MutatesAndBumpsUpdatedAt()
    {
        var evt = CrimeEvent.Create(
            Guid.NewGuid(), "Original", EventType.Other, null, null, OccurredUtc, 1, null, null, NowUtc);

        var later = NowUtc.AddHours(1);
        evt.Update(
            title: "Updated",
            eventType: EventType.Fraud,
            description: "New details",
            address: "New address",
            occurredAt: OccurredUtc,
            severity: 5,
            latitude: 40.0,
            longitude: -70.0,
            nowUtc: later);

        Assert.Equal("Updated", evt.Title);
        Assert.Equal(EventType.Fraud, evt.EventType);
        Assert.Equal("New details", evt.Description);
        Assert.Equal("New address", evt.Address);
        Assert.Equal(5, evt.Severity);
        Assert.Equal(40.0, evt.Latitude);
        Assert.Equal(-70.0, evt.Longitude);
        Assert.Equal(NowUtc, evt.CreatedAt);
        Assert.Equal(later, evt.UpdatedAt);
    }

    [Fact]
    public void Update_WithEmptyTitle_Throws()
    {
        var evt = CrimeEvent.Create(
            Guid.NewGuid(), "Original", EventType.Other, null, null, OccurredUtc, 1, null, null, NowUtc);

        Assert.Throws<ArgumentException>(() => evt.Update(
            title: "", eventType: EventType.Other, description: null, address: null, occurredAt: OccurredUtc, severity: 1,
            latitude: null, longitude: null, nowUtc: NowUtc));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    public void Create_WithUnknownEventType_Throws(int eventType)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CrimeEvent.Create(
            Guid.NewGuid(), "Title", (EventType)eventType, null, null, OccurredUtc, 1, null, null, NowUtc));
    }

    [Fact]
    public void AttachTo_LocationWithinRadius_SetsLocationId()
    {
        var evt = EventAt(50.0, 14.0);
        var location = Location.Create(Guid.NewGuid(), 50.0003, 14.0, null, NowUtc); // ~33 m

        evt.AttachTo(location);

        Assert.Equal(location.Id, evt.LocationId);
    }

    [Fact]
    public void AttachTo_LocationBeyondRadius_Throws()
    {
        var evt = EventAt(50.0, 14.0);
        var location = Location.Create(Guid.NewGuid(), 50.0006, 14.0, null, NowUtc); // ~67 m

        Assert.Throws<InvalidOperationException>(() => evt.AttachTo(location));
    }

    [Fact]
    public void AttachTo_EventWithoutCoordinates_Throws()
    {
        var evt = CrimeEvent.Create(
            Guid.NewGuid(), "Title", EventType.Other, null, null, OccurredUtc, 1, null, null, NowUtc);
        var location = Location.Create(Guid.NewGuid(), 50.0, 14.0, null, NowUtc);

        Assert.Throws<InvalidOperationException>(() => evt.AttachTo(location));
    }

    [Theory]
    [InlineData(50.0, 14.0, true)]
    [InlineData(50.0001, 14.0, false)]
    [InlineData(null, null, false)]
    public void Update_KeepsLocationOnlyWhileCoordinatesAreUnchanged(double? latitude, double? longitude, bool kept)
    {
        var evt = EventAt(50.0, 14.0);
        var location = Location.Create(Guid.NewGuid(), 50.0, 14.0, null, NowUtc);
        evt.AttachTo(location);

        evt.Update("Title", EventType.Theft, null, null, OccurredUtc, 2, latitude, longitude, NowUtc.AddHours(1));

        Assert.Equal(kept ? location.Id : null, evt.LocationId);
    }

    private static CrimeEvent EventAt(double latitude, double longitude) => CrimeEvent.Create(
        Guid.NewGuid(), "Title", EventType.Other, null, null, OccurredUtc, 1, latitude, longitude, NowUtc);
}
