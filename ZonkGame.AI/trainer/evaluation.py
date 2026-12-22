"""Win rate against a fixed opponent. This is the metric that shows if the training works."""

from __future__ import annotations

from typing import NamedTuple

import numpy as np

from simulator.batch import BatchGames
from trainer.players import Player


class WinRate(NamedTuple):
    value: float
    error: float  # half of the 95% confidence interval

    def __str__(self) -> str:
        return f"{self.value:.1%} ± {self.error:.1%}"


def win_rate(
    player: Player,
    opponent: Player,
    target: int,
    games: int = 4000,
    rng: np.random.Generator | None = None,
    max_steps: int = 20_000,
) -> WinRate:
    """Plays whole games from zero, the dice decide who goes first. The first result of every game counts."""
    batch = BatchGames(games, target, rng=rng)
    winners = np.full(games, -1)

    for _ in range(max_steps):
        options = batch.roll()
        mine = player(batch, options)
        other = opponent(batch, options)
        my_turn = batch.current == 0
        finished = batch.step(
            np.where(my_turn, mine.choice, other.choice),
            np.where(my_turn, mine.bank, other.bank),
        )
        new = winners[finished.games] < 0
        winners[finished.games[new]] = finished.winners[new]
        if (winners >= 0).all():
            break
    else:
        raise RuntimeError(f"{(winners < 0).sum()} games did not finish in {max_steps} steps")

    value = float((winners == 0).mean())
    return WinRate(value, float(1.96 * np.sqrt(value * (1 - value) / games)))
