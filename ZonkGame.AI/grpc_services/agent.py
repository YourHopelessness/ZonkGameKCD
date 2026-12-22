"""Decisions of the trained model for a single game."""

from __future__ import annotations

from enum import Enum
from typing import NamedTuple, Sequence

import numpy as np

from simulator import rules
from simulator.batch import SCORE_STEP, RollOptions
from trainer.network import ValueNetwork
from trainer.players import choose_bank, choose_dice, move_values, turn_start_value


class Difficulty(Enum):
    """The value is the temperature: how much worse a move can look and still be chosen."""

    EASY = 0.15
    MEDIUM = 0.05
    HARD = 0.0


class TurnState(NamedTuple):
    player_score: int
    opponent_score: int
    turn_score: int
    dice: int
    target: int


class Agent:
    def __init__(self, network: ValueNetwork, rng: np.random.Generator | None = None) -> None:
        self._network = network
        self._rng = rng or np.random.default_rng()

    def select_dice(self, turn: TurnState, roll: Sequence[int], difficulty: Difficulty) -> tuple[int, ...]:
        """Dice to set aside. Empty if nothing in the roll scores."""
        _check(turn)
        if len(roll) != turn.dice or any(die not in rules.FACES for die in roll):
            raise ValueError(f"{list(roll)} is not a roll of {turn.dice} dice")
        selections = rules.best_selections(roll)
        if not selections:
            return ()

        turn_score = np.array([[turn.turn_score + s.score for s in selections]])
        options = RollOptions(
            valid=np.ones(turn_score.shape, dtype=bool),
            turn_score=turn_score,
            dice=np.array([[rules.dice_left(turn.dice, len(s.dice)) for s in selections]]),
            wins=turn_score >= turn.target - turn.player_score,
            failed=np.zeros(1, dtype=bool),
        )
        values = move_values(self._network, *self._points_left(turn), options)
        return selections[choose_dice(values, difficulty.value, self._rng)[0]].dice

    def should_continue(self, turn: TurnState, difficulty: Difficulty) -> bool:
        """Whether to roll again. `turn` already includes the dice that were set aside."""
        _check(turn)
        if turn.player_score + turn.turn_score >= turn.target:
            return False
        my_left, opponent_left = self._points_left(turn)
        turn_score = np.array([turn.turn_score])
        bank = 1 - turn_start_value(self._network, opponent_left, my_left - turn_score)
        risk = self._network.predict(my_left, opponent_left, turn_score, np.array([turn.dice]))
        return not choose_bank(bank, risk, difficulty.value, self._rng)[0]

    def _points_left(self, turn: TurnState) -> tuple[np.ndarray, np.ndarray]:
        """Points left for both players, not more than the network has seen in training.

        A longer game is played as if it had just begun, until the scores get close enough.
        """
        def limit(score: int) -> np.ndarray:
            return np.array([min(max(turn.target - score, SCORE_STEP), self._network.target)])

        return limit(turn.player_score), limit(turn.opponent_score)


def _check(turn: TurnState) -> None:
    if not 1 <= turn.dice <= rules.DICE_COUNT:
        raise ValueError(f"The number of dice must be from 1 to {rules.DICE_COUNT}, got {turn.dice}")
    if turn.target <= 0:
        raise ValueError(f"The target must be positive, got {turn.target}")
    if min(turn.player_score, turn.opponent_score, turn.turn_score) < 0:
        raise ValueError("Scores must not be negative")
