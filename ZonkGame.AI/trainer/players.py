"""Players for BatchGames. A player returns the chosen selection and whether to take the points."""

from __future__ import annotations

from typing import Callable, NamedTuple

import numpy as np

from simulator.batch import BatchGames, RollOptions
from simulator.rules import DICE_COUNT
from trainer.network import ValueNetwork


class Moves(NamedTuple):
    choice: np.ndarray
    bank: np.ndarray


Player = Callable[[BatchGames, RollOptions], Moves]


class MoveValues(NamedTuple):
    """Chance to win after each move, -1 if the move is not available."""

    bank: np.ndarray
    risk: np.ndarray

    def best(self) -> np.ndarray:
        return np.maximum(self.bank, self.risk).max(axis=1)

    def best_moves(self) -> Moves:
        return self._moves(np.concatenate(self, axis=1).argmax(axis=1))

    def random_moves(self, rng: np.random.Generator) -> Moves:
        values = np.concatenate(self, axis=1)
        return self._moves(np.where(values >= 0, rng.random(values.shape), -1).argmax(axis=1))

    def _moves(self, index: np.ndarray) -> Moves:
        columns = self.bank.shape[1]
        return Moves(index % columns, index < columns)


def move_values(
    network: ValueNetwork,
    my_left: np.ndarray,
    opponent_left: np.ndarray,
    options: RollOptions,
) -> MoveValues:
    """Values every move by the position it leads to."""
    bank = np.where(options.wins, 1.0, -1.0)
    risk = np.full(options.valid.shape, -1.0)

    rows, columns = np.nonzero(options.valid & ~options.wins)
    if len(rows):
        my_left, opponent_left = my_left[rows], opponent_left[rows]
        turn_score = options.turn_score[rows, columns]
        # The points are taken: the opponent rolls next, and their loss is our win
        bank[rows, columns] = 1 - turn_start_value(network, opponent_left, my_left - turn_score)
        # The points stay at risk: we roll again
        risk[rows, columns] = network.predict(
            my_left, opponent_left, turn_score, options.dice[rows, columns])
    return MoveValues(bank, risk)


def turn_start_value(network: ValueNetwork, my_left: np.ndarray, opponent_left: np.ndarray) -> np.ndarray:
    """Chance to win for a player who starts a turn."""
    count = len(my_left)
    return network.predict(
        my_left, opponent_left, np.zeros(count, np.int64), np.full(count, DICE_COUNT))


def network_player(
    network: ValueNetwork,
    temperature: float = 0.0,
    rng: np.random.Generator | None = None,
) -> Player:
    """Makes the move with the best chance to win. With a temperature it sometimes makes mistakes."""
    rng = rng or np.random.default_rng()

    def play(games: BatchGames, options: RollOptions) -> Moves:
        values = move_values(network, games.my_left, games.opponent_left, options)
        choice = choose_dice(values, temperature, rng)
        rows = np.arange(games.size)
        return Moves(choice, choose_bank(values.bank[rows, choice], values.risk[rows, choice], temperature, rng))

    return play


def choose_dice(values: MoveValues, temperature: float, rng: np.random.Generator) -> np.ndarray:
    """Selection for each row. A selection that wins the game is never missed."""
    best = np.maximum(values.bank, values.risk)
    noisy = _add_noise(best, temperature, rng)
    noisy[best < 0] = -np.inf
    noisy[values.bank == 1] = np.inf
    return noisy.argmax(axis=1)


def choose_bank(bank: np.ndarray, risk: np.ndarray, temperature: float, rng: np.random.Generator) -> np.ndarray:
    """Whether to take the points. The points that win the game are always taken."""
    return (bank == 1) | (_add_noise(bank, temperature, rng) >= _add_noise(risk, temperature, rng))


def _add_noise(values: np.ndarray, temperature: float, rng: np.random.Generator) -> np.ndarray:
    """The best of the noisy values is a softmax choice: the smaller the loss, the likelier the mistake."""
    return values + temperature * rng.gumbel(size=values.shape) if temperature else values.copy()


def random_player(rng: np.random.Generator) -> Player:
    """Takes random scoring dice and stops with probability 1/2."""

    def play(games: BatchGames, options: RollOptions) -> Moves:
        choice = np.where(options.valid, rng.random(options.valid.shape), -1).argmax(axis=1)
        return Moves(choice, rng.random(games.size) < 0.5)

    return play


def simple_player(threshold: int = 300) -> Player:
    """Takes the most expensive dice and stops at the threshold, but never with six dice to throw."""

    def play(games: BatchGames, options: RollOptions) -> Moves:
        # The first selection is the most expensive one
        choice = np.zeros(games.size, np.int64)
        enough = (options.turn_score[:, 0] >= threshold) & (options.dice[:, 0] < DICE_COUNT)
        return Moves(choice, enough | options.wins[:, 0])

    return play
