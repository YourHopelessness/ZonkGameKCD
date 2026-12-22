"""Many independent games played at once with numpy. This is the source of training data."""

from __future__ import annotations

from typing import NamedTuple

import numpy as np

from simulator import opening, rules

# Every score is a multiple of 50
SCORE_STEP = 50


class RollOptions(NamedTuple):
    """Choices after a roll. Rows are games, columns are selections."""

    valid: np.ndarray  # the selection exists
    turn_score: np.ndarray  # points at risk if it is chosen
    dice: np.ndarray  # dice for the next roll if it is chosen
    wins: np.ndarray  # taking the points wins the game
    failed: np.ndarray  # one value per game: nothing scores, the turn is lost


class Finished(NamedTuple):
    """Games that ended on this step."""

    games: np.ndarray
    winners: np.ndarray


class BatchGames:
    """Games are described by the points left to win, so any smaller target is part of a bigger one.

    Finished games restart at once. `random_start_share` of them begin from a random score:
    this way close endings are seen as often as openings.
    """

    def __init__(
        self,
        size: int,
        target: int = 3000,
        random_start_share: float = 0.0,
        rng: np.random.Generator | None = None,
    ) -> None:
        if size <= 0:
            raise ValueError("The number of games must be positive")
        if target <= 0 or target % SCORE_STEP:
            raise ValueError(f"The target must be a positive multiple of {SCORE_STEP}")
        if not 0 <= random_start_share <= 1:
            raise ValueError("random_start_share must be between 0 and 1")

        self.size = size
        self.target = target
        self.random_start_share = random_start_share
        self.rng = rng or np.random.default_rng()

        self.left = np.empty((size, 2), dtype=np.int64)  # points left, by player
        self.current = np.empty(size, dtype=np.int64)
        self.turn_score = np.empty(size, dtype=np.int64)
        self.dice = np.empty(size, dtype=np.int64)
        self._rows = np.arange(size)
        self._options: RollOptions | None = None
        self._restart(self._rows)

    @property
    def my_left(self) -> np.ndarray:
        """Points left for the player to move."""
        return self.left[self._rows, self.current]

    @property
    def opponent_left(self) -> np.ndarray:
        return self.left[self._rows, 1 - self.current]

    def roll(self) -> RollOptions:
        """Throw the dice in every game."""
        if self._options is not None:
            raise RuntimeError("Call step() before the next roll")

        faces = self.rng.integers(0, 6, (self.size, rules.DICE_COUNT))
        thrown = np.arange(rules.DICE_COUNT) < self.dice[:, None]
        roll_ids = _ROLL_IDS[(_FACE_KEYS[faces] * thrown).sum(axis=1)]

        valid = _VALID[roll_ids]
        turn_score = self.turn_score[:, None] + _SCORES[roll_ids]
        dice = self.dice[:, None] - _TAKEN[roll_ids]
        dice[dice == 0] = rules.DICE_COUNT
        self._options = RollOptions(
            valid=valid,
            turn_score=turn_score,
            dice=dice,
            wins=valid & (turn_score >= self.my_left[:, None]),
            failed=~valid.any(axis=1),
        )
        return self._options

    def step(self, choice: np.ndarray, bank: np.ndarray) -> Finished:
        """Apply the chosen selection in every game. The choice is ignored where the roll failed."""
        options = self._options
        if options is None:
            raise RuntimeError("Call roll() before step()")
        choice = np.asarray(choice)
        bank = np.asarray(bank, dtype=bool)
        if not (options.valid[self._rows, choice] | options.failed).all():
            raise ValueError("An unavailable selection was chosen")
        self._options = None

        banked = bank & ~options.failed
        ended = bank | options.failed
        won = banked & options.wins[self._rows, choice]
        turn_score = options.turn_score[self._rows, choice]

        self.left[self._rows[banked], self.current[banked]] -= turn_score[banked]
        finished = Finished(np.flatnonzero(won), self.current[won])

        self.turn_score = np.where(ended, 0, turn_score)
        self.dice = np.where(ended, rules.DICE_COUNT, options.dice[self._rows, choice])
        self.current = np.where(ended, 1 - self.current, self.current)
        self._restart(finished.games)
        return finished

    def _restart(self, games: np.ndarray) -> None:
        count = len(games)
        self.left[games] = self.target
        randomized = games[self.rng.random(count) < self.random_start_share]
        steps = self.target // SCORE_STEP
        self.left[randomized] = SCORE_STEP * self.rng.integers(1, steps + 1, (len(randomized), 2))
        self.current[games] = opening.first_players(count, self.rng)
        self.turn_score[games] = 0
        self.dice[games] = rules.DICE_COUNT


# ----------------------------------------------------------------------
# Lookup tables: a roll is encoded by the number of dice of each face
# ----------------------------------------------------------------------
_FACE_KEYS = (rules.DICE_COUNT + 1) ** np.arange(6)


def _build_tables() -> tuple[np.ndarray, ...]:
    rolls = rules.all_rolls()
    options = [rules.best_selections(roll) for roll in rolls]
    shape = (len(rolls), max(map(len, options)))

    roll_ids = np.full((rules.DICE_COUNT + 1) ** 6, -1, dtype=np.int64)
    scores = np.zeros(shape, dtype=np.int64)
    taken = np.zeros(shape, dtype=np.int64)
    valid = np.zeros(shape, dtype=bool)
    for row, (roll, selections) in enumerate(zip(rolls, options)):
        roll_ids[sum(_FACE_KEYS[die - 1] for die in roll)] = row
        for column, selection in enumerate(selections):
            scores[row, column] = selection.score
            taken[row, column] = len(selection.dice)
            valid[row, column] = True
    return roll_ids, scores, taken, valid


_ROLL_IDS, _SCORES, _TAKEN, _VALID = _build_tables()
