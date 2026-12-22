"""A single game between two players, without the server."""

from __future__ import annotations

import random
from collections import Counter
from dataclasses import dataclass, field
from typing import Callable, NamedTuple, Sequence

from simulator import opening, rules


class TurnView(NamedTuple):
    """What the player to move knows before choosing dice."""

    my_score: int
    opponent_score: int
    turn_score: int
    dice: int
    target: int


class Decision(NamedTuple):
    """Dice to set aside and whether to take the points and end the turn."""

    dice: Sequence[int]
    bank: bool


Policy = Callable[[TurnView, tuple[int, ...]], Decision]


@dataclass
class Game:
    """State of the game.

    The game ends as soon as a player takes enough points,
    the same as on the server.
    """

    target: int
    current: int = 0
    rng: random.Random = field(default_factory=random.Random)
    scores: list[int] = field(default_factory=lambda: [0, 0])
    turn_score: int = 0
    dice: int = rules.DICE_COUNT
    winner: int | None = None
    _pending: tuple[int, ...] | None = field(default=None, init=False, repr=False)

    def view(self) -> TurnView:
        return TurnView(
            self.scores[self.current],
            self.scores[1 - self.current],
            self.turn_score,
            self.dice,
            self.target,
        )

    def roll(self, dice: Sequence[int] | None = None) -> tuple[int, ...] | None:
        """Throw the dice. Returns None if nothing scores: the turn is lost and passes on.

        A known roll can be passed instead of a random one, for tests and replays.
        """
        self._check_active()
        if self._pending is not None:
            raise RuntimeError("Choose dice from the previous roll first")

        rolled = tuple(dice) if dice is not None else tuple(
            self.rng.randint(1, 6) for _ in range(self.dice)
        )
        if len(rolled) != self.dice:
            raise ValueError(f"Expected {self.dice} dice, got {len(rolled)}")

        if not rules.selections(rolled):
            self._next_player()
            return None

        self._pending = rolled
        return rolled

    def choose(self, dice: Sequence[int], bank: bool) -> None:
        """Set the dice aside, then either take the points or keep them at risk."""
        self._check_active()
        if self._pending is None:
            raise RuntimeError("Roll the dice first")
        if Counter(dice) - Counter(self._pending):
            raise ValueError(f"{list(dice)} was not rolled: {list(self._pending)}")
        points = rules.score(dice)
        if points == 0:
            raise ValueError(f"{list(dice)} contains dice that do not score")

        self._pending = None
        self.turn_score += points
        self.dice = rules.dice_left(self.dice, len(dice))

        if bank:
            self.scores[self.current] += self.turn_score
            if self.scores[self.current] >= self.target:
                self.winner = self.current
            else:
                self._next_player()

    def _next_player(self) -> None:
        self.current = 1 - self.current
        self.turn_score = 0
        self.dice = rules.DICE_COUNT

    def _check_active(self) -> None:
        if self.winner is not None:
            raise RuntimeError("The game is over")


def play(
    policies: tuple[Policy, Policy],
    target: int,
    first: int | None = None,
    rng: random.Random | None = None,
    max_rolls: int = 100_000,
) -> int:
    """Play the game to the end and return the index of the winner.

    Without `first` the players throw dice for the first turn.
    """
    rng = rng or random.Random()
    if first is None:
        first = opening.first_player(rng)
    game = Game(target, current=first, rng=rng)
    for _ in range(max_rolls):
        policy = policies[game.current]
        view = game.view()
        rolled = game.roll()
        if rolled is None:
            continue
        game.choose(*policy(view, rolled))
        if game.winner is not None:
            return game.winner
    raise RuntimeError(f"No winner after {max_rolls} rolls")
