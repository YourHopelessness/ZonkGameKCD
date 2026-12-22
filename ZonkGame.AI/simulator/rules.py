"""Dice rules. Must match ZonkGame.FSM/FSM/DicesCombinationsExtension.cs.

Both implementations are checked against ZonkGame.FSM.Tests/Fixtures/dice_rules.json.
"""

from __future__ import annotations

from functools import lru_cache
from itertools import combinations, combinations_with_replacement
from typing import Iterable, NamedTuple

DICE_COUNT = 6
FACES = range(1, 7)

# Straights and their scores
STREETS = (
    ((1, 2, 3, 4, 5, 6), 1500),
    ((1, 2, 3, 4, 5), 500),
    ((2, 3, 4, 5, 6), 750),
)


class Selection(NamedTuple):
    """Dice that can be set aside and the points they give."""

    dice: tuple[int, ...]
    score: int


def score(dice: Iterable[int]) -> int:
    """Best score for the dice, 0 if at least one of them does not score."""
    return _score(tuple(sorted(dice)))


def selections(roll: Iterable[int]) -> tuple[Selection, ...]:
    """Every scoring selection from the roll, the most expensive first. Empty if the roll failed."""
    return _selections(tuple(sorted(roll)))


def best_selections(roll: Iterable[int]) -> tuple[Selection, ...]:
    """The most expensive selection for each number of dice taken.

    With the same number of dice left more points are never worse,
    so a player does not have to consider the other selections.
    """
    return _best_selections(tuple(sorted(roll)))


def dice_left(dice: int, taken: int) -> int:
    """Dice for the next roll. When all of them have scored, all six are thrown again."""
    if not 1 <= taken <= dice:
        raise ValueError(f"Cannot take {taken} of {dice} dice")
    return dice - taken or DICE_COUNT


def all_rolls() -> list[tuple[int, ...]]:
    """Every distinct roll of one to six dice, order of the dice ignored."""
    return [
        roll
        for count in range(1, DICE_COUNT + 1)
        for roll in combinations_with_replacement(FACES, count)
    ]


@lru_cache(maxsize=None)
def _score(dice: tuple[int, ...]) -> int:
    if any(die not in FACES for die in dice):
        return 0

    best = _groups_score(dice) or 0
    for street, street_score in STREETS:
        rest = _without(dice, street)
        if rest is None:
            continue
        rest_score = _groups_score(rest)
        if rest_score is not None:
            best = max(best, street_score + rest_score)
    return best


def _groups_score(dice: tuple[int, ...]) -> int | None:
    """Score without straights, None if some dice do not score."""
    total = 0
    for die in set(dice):
        count = dice.count(die)
        if count >= 3:
            # Each die after the third doubles the score
            total += (1000 if die == 1 else die * 100) * 2 ** (count - 3)
        elif die == 1:
            total += count * 100
        elif die == 5:
            total += count * 50
        else:
            return None
    return total


def _without(dice: tuple[int, ...], removed: tuple[int, ...]) -> tuple[int, ...] | None:
    """The dice left after removing the given ones, None if they are not all there."""
    rest = list(dice)
    for die in removed:
        if die not in rest:
            return None
        rest.remove(die)
    return tuple(rest)


@lru_cache(maxsize=None)
def _selections(roll: tuple[int, ...]) -> tuple[Selection, ...]:
    subsets = {
        subset
        for count in range(1, len(roll) + 1)
        for subset in combinations(roll, count)
    }
    found = [Selection(subset, _score(subset)) for subset in subsets if _score(subset) > 0]
    return tuple(sorted(found, key=lambda s: (-s.score, len(s.dice), s.dice)))


@lru_cache(maxsize=None)
def _best_selections(roll: tuple[int, ...]) -> tuple[Selection, ...]:
    best: dict[int, Selection] = {}
    for selection in _selections(roll):
        best.setdefault(len(selection.dice), selection)
    return tuple(best.values())
