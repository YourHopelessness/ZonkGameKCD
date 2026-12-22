"""Who goes first: each player throws three dice, the larger sum wins, equal sums are thrown again."""

from __future__ import annotations

import random

import numpy as np

DICE_COUNT = 3


def first_player(rng: random.Random) -> int:
    """Index of the player who goes first."""
    while True:
        mine, other = (sum(rng.randint(1, 6) for _ in range(DICE_COUNT)) for _ in range(2))
        if mine != other:
            return int(other > mine)


def first_players(count: int, rng: np.random.Generator) -> np.ndarray:
    """The same for many games at once."""
    first = np.empty(count, dtype=np.int64)
    waiting = np.arange(count)
    while len(waiting):
        sums = rng.integers(1, 7, (len(waiting), 2, DICE_COUNT)).sum(axis=2)
        first[waiting] = sums[:, 1] > sums[:, 0]
        waiting = waiting[sums[:, 0] == sums[:, 1]]
    return first
