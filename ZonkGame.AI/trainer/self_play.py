"""Training on games of the network against itself.

The only reward is the result of the game: 1 for a win, 0 for a loss. After each roll the value of
the position moves towards the value of the best move, so the result spreads back from the last turns.
"""

from __future__ import annotations

from dataclasses import dataclass

import numpy as np

from simulator.batch import BatchGames
from trainer.network import Adam, ValueNetwork
from trainer.players import move_values, turn_start_value


@dataclass(frozen=True)
class TrainingConfig:
    target: int = 3000
    steps: int = 6000
    games: int = 1024  # games played at once, one roll of each is a training batch
    hidden: int = 64
    learning_rate: float = 2e-3  # decreases to min_learning_rate by the end
    min_learning_rate: float = 5e-5
    exploration: float = 0.1  # share of random moves
    random_start_share: float = 0.7  # share of games that start from a random score
    target_update: int = 50  # steps between updates of the network that gives expected values
    seed: int = 1


class SelfPlayTrainer:
    def __init__(self, config: TrainingConfig) -> None:
        if config.steps <= 0:
            raise ValueError("The number of steps must be positive")
        self.config = config
        self.rng = np.random.default_rng(config.seed)
        self.games = BatchGames(config.games, config.target, config.random_start_share, self.rng)
        self.network = ValueNetwork(config.target, config.hidden, self.rng)
        self.step_number = 0
        self._expected_network = self.network.copy()
        self._optimizer = Adam(self.network.weights)

    def step(self) -> float:
        """One roll in every game and one update of the network. Returns the loss."""
        config, games = self.config, self.games
        position = (games.my_left, games.opponent_left, games.turn_score, games.dice)

        options = games.roll()
        values = move_values(self._expected_network, games.my_left, games.opponent_left, options)
        expected = values.best()
        failed = options.failed
        if failed.any():
            # The turn is lost and the opponent rolls next
            expected[failed] = 1 - turn_start_value(
                self._expected_network, games.opponent_left[failed], games.my_left[failed])

        gradients, loss = self.network.gradients(*position, expected)
        rest = 1 - self.step_number / config.steps
        rate = config.min_learning_rate + (config.learning_rate - config.min_learning_rate) * max(rest, 0)
        self._optimizer.update(self.network.weights, gradients, rate)

        self.step_number += 1
        if self.step_number % config.target_update == 0:
            self._expected_network = self.network.copy()

        best, random = values.best_moves(), values.random_moves(self.rng)
        explore = self.rng.random(games.size) < config.exploration
        games.step(
            np.where(explore, random.choice, best.choice),
            np.where(explore, random.bank, best.bank),
        )
        return loss
