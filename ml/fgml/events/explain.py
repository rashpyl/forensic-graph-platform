"""Explanations of event-link suggestions in words an analyst reads.

Every suggestion carries the feature groups of :func:`fgml.events.model.EventLinkModel.contributions`
that moved its probability most, each with its effect on the log-odds (positive: towards
"related") and a short text with the actual value, e.g. ``9 minutes apart``,
``0.8 km apart``, ``Burglary → Traffic offense``, ``shared rare words: kia, sportage``.
"""

from __future__ import annotations

import numpy as np
import pandas as pd

from fgml.events.features import GETAWAY_HOURS, GETAWAY_KM

#: How many factors a suggestion lists.
FACTORS = 4


def duration(hours: float) -> str:
    if hours < 1:
        minutes = max(1, round(hours * 60))
        return f"{minutes} minute{'s' if minutes != 1 else ''}"
    if hours < 48:
        h = round(hours)
        return f"{h} hour{'s' if h != 1 else ''}"
    days = round(hours / 24)
    return f"{days} days"


def distance(km: float) -> str:
    if km < 1:
        return f"{round(km * 1000, -1):.0f} m"
    return f"{km:.1f} km" if km < 10 else f"{km:.0f} km"


#: From here on, a distance or a gap that counts *for* a link is explained by the type pair.
FAR_KM = 50.0
LONG_HOURS = 72.0


def factor_text(group: str, x: pd.Series, type_pair: str, shared_words: list[str], effect: float = 0.0) -> str:
    """The phrase for one feature group of one pair (``x``: its features, ``effect``: its contribution).

    A large distance or a long gap that raises the probability would read as a paradox,
    so it says why: the recorded links of this type pair are often far apart (a courier's
    car ticketed abroad, a stolen car used months later).
    """
    match group:
        case "distance":
            km = float(np.expm1(x["log_km"]))
            note = f", common among linked {type_pair} pairs" if effect > 0 and km > FAR_KM else ""
            return f"{distance(km)} apart{note}"
        case "time apart":
            hours = float(np.expm1(x["log_hours"]))
            note = f", common among linked {type_pair} pairs" if effect > 0 and hours > LONG_HOURS else ""
            return f"{duration(hours)} apart{note}"
        case "type pair":
            return type_pair
        case "description":
            if shared_words:
                return "similar descriptions; shared rare words: " + ", ".join(shared_words)
            return "similar descriptions" if x["text"] >= 0.2 else "different descriptions"
        case "same place":
            return "same place" if x["same_location"] else "different places"
        case "shared persons":
            n = round(float(np.expm1(x["shared_persons"])))
            return f"{n} shared person{'s' if n != 1 else ''}" if n else "no shared persons"
        case "time of day":
            hours = float(x["hour_diff"]) * 12
            return "same time of day" if hours < 1 else f"{duration(hours)} apart in time of day"
        case "weekday":
            return "same weekday" if x["same_weekday"] else "different weekdays"
        case "same type":
            return "same type" if x["same_type"] else "different types"
        case "getaway rule":
            if x["rule_getaway"]:
                return f"burglary or robbery followed by a traffic offence within {GETAWAY_KM:g} km and {GETAWAY_HOURS * 60:.0f} minutes"
            return "not a burglary followed by a traffic offence nearby"
    raise ValueError(f"Unknown feature group {group!r}.")


def explain(contributions: pd.Series, x: pd.Series, type_pair: str, shared_words: list[str], factors: int = FACTORS) -> list[dict]:
    """The ``factors`` groups with the largest effect, strongest first.

    The description is always listed when it speaks for a link: the shared car, item or
    place is what an analyst checks first, even when distance and time weigh more.
    """
    order = list(contributions.abs().sort_values(ascending=False).index)
    chosen = order[:factors]
    if "description" in contributions and contributions["description"] > 0 and "description" not in chosen:
        chosen = chosen[: factors - 1] + ["description"]
    top = contributions[chosen].reindex(sorted(chosen, key=lambda g: -abs(contributions[g])))
    return [
        {"factor": group, "effect": round(float(effect), 3), "text": factor_text(group, x, type_pair, shared_words, float(effect))}
        for group, effect in top.items()
    ]
