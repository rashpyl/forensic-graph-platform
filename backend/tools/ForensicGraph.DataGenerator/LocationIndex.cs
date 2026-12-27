using ForensicGraph.Domain.Locations;

namespace ForensicGraph.DataGenerator;

/// <summary>
/// Assigns locations with the same 50 m rule as <c>CrimeEventService</c>: the nearest
/// existing location within <see cref="Location.MatchRadiusMeters"/> (ties go to the
/// older one, see <see cref="Location.FindNearest"/>), otherwise a new location at the
/// event's coordinates. Events must be passed in creation order, as the application
/// sees them. A grid of 0.002° cells keeps the candidate list short: at the
/// generator's latitudes a cell is at least ~130 m wide, so the 3 × 3 block around a
/// point covers the whole radius.
/// </summary>
internal sealed class LocationIndex
{
    private const double CellDegrees = 0.002;

    private readonly Dictionary<(int Row, int Column), List<Location>> _cells = new();
    private readonly List<Location> _all = new();

    public IReadOnlyList<Location> All => _all;

    /// <param name="usable">If given, only locations it accepts can be joined.</param>
    public Location Resolve(
        double latitude,
        double longitude,
        string? address,
        DateTime createdAt,
        Func<Guid> newId,
        Func<Location, bool>? usable = null)
    {
        var (row, column) = Cell(latitude, longitude);
        var candidates = new List<Location>();
        for (var r = row - 1; r <= row + 1; r++)
        {
            for (var c = column - 1; c <= column + 1; c++)
            {
                if (_cells.TryGetValue((r, c), out var cell))
                {
                    candidates.AddRange(usable is null ? cell : cell.Where(usable));
                }
            }
        }

        var nearest = Location.FindNearest(candidates, latitude, longitude);
        if (nearest is not null)
        {
            return nearest;
        }

        var location = Location.Create(newId(), latitude, longitude, address, createdAt);
        if (!_cells.TryGetValue((row, column), out var home))
        {
            home = new List<Location>();
            _cells[(row, column)] = home;
        }

        home.Add(location);
        _all.Add(location);
        return location;
    }

    private static (int Row, int Column) Cell(double latitude, double longitude) =>
        ((int)Math.Floor(latitude / CellDegrees), (int)Math.Floor(longitude / CellDegrees));
}
