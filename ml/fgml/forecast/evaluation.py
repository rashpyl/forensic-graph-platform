"""True groups of the generator, for checking forecasts against what really followed."""

from __future__ import annotations

from collections import defaultdict

from fgml.events.data import EventData
from fgml.forecast.cases import History


def true_groups(data: EventData, h: History) -> dict[int, frozenset]:
    """Event index -> the chains and series it belongs to."""
    index = {e: i for i, e in enumerate(h.ids)}
    out: dict[int, set] = defaultdict(set)
    for kind, groups in (("chain", data.truth.chains), ("series", data.truth.series)):
        for g in groups:
            for e in g.events:
                out[index[e]].add((kind, g.id))
    return {e: frozenset(g) for e, g in out.items()}
