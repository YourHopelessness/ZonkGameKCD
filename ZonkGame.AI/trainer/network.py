"""A small network that estimates the chance to win. Plain numpy: it is trained on a CPU in seconds."""

from __future__ import annotations

from pathlib import Path

import numpy as np

from simulator.rules import DICE_COUNT

INPUTS = 4 + DICE_COUNT


class ValueNetwork:
    """Estimates the probability that the player who is about to roll wins the game.

    The input is only what matters for the decision: points left for both players,
    points at risk in this turn and the number of dice. `target` is the largest target
    the network is trained for. Games with smaller targets use the same network.
    """

    def __init__(self, target: int, hidden: int = 64, rng: np.random.Generator | None = None) -> None:
        rng = rng or np.random.default_rng()
        self.target = target
        self.weights: list[np.ndarray] = []
        for inputs, outputs in ((INPUTS, hidden), (hidden, hidden), (hidden, 1)):
            self.weights.append(rng.normal(0, np.sqrt(2 / inputs), (inputs, outputs)).astype(np.float32))
            self.weights.append(np.zeros(outputs, np.float32))

    def predict(self, my_left, opponent_left, turn_score, dice) -> np.ndarray:
        """Chance to win, one value per position."""
        return self._forward(self._inputs(my_left, opponent_left, turn_score, dice))[-1]

    def gradients(self, my_left, opponent_left, turn_score, dice, expected) -> tuple[list[np.ndarray], float]:
        """Gradients of the cross-entropy for each weight, and its value."""
        inputs = self._inputs(my_left, opponent_left, turn_score, dice)
        first, second, chance = self._forward(inputs)

        error = ((chance - expected) / len(chance))[:, None].astype(np.float32)
        second_error = (error @ self.weights[4].T) * (second > 0)
        first_error = (second_error @ self.weights[2].T) * (first > 0)

        safe = np.clip(chance, 1e-7, 1 - 1e-7)
        loss = -np.mean(expected * np.log(safe) + (1 - expected) * np.log(1 - safe))
        return [
            inputs.T @ first_error, first_error.sum(axis=0),
            first.T @ second_error, second_error.sum(axis=0),
            second.T @ error, error.sum(axis=0),
        ], float(loss)

    def copy(self) -> ValueNetwork:
        clone = object.__new__(ValueNetwork)
        clone.target = self.target
        clone.weights = [weight.copy() for weight in self.weights]
        return clone

    def save(self, path: str | Path) -> None:
        path = Path(path)
        path.parent.mkdir(parents=True, exist_ok=True)
        np.savez(path, target=self.target, **{f"w{i}": weight for i, weight in enumerate(self.weights)})

    @classmethod
    def load(cls, path: str | Path) -> ValueNetwork:
        network = object.__new__(cls)
        with np.load(path) as data:
            network.target = int(data["target"])
            network.weights = [data[f"w{i}"] for i in range(6)]
        return network

    def _inputs(self, my_left, opponent_left, turn_score, dice) -> np.ndarray:
        inputs = np.zeros((len(my_left), INPUTS), np.float32)
        inputs[:, 0] = my_left / self.target
        inputs[:, 1] = opponent_left / self.target
        inputs[:, 2] = turn_score / self.target
        inputs[:, 3] = np.maximum(my_left - turn_score, 0) / self.target
        inputs[np.arange(len(inputs)), 3 + dice] = 1
        return inputs

    def _forward(self, inputs: np.ndarray) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
        w = self.weights
        first = np.maximum(inputs @ w[0] + w[1], 0)
        second = np.maximum(first @ w[2] + w[3], 0)
        return first, second, 1 / (1 + np.exp(-(second @ w[4] + w[5])[:, 0]))


class Adam:
    """The Adam optimizer. Updates the weights in place."""

    def __init__(self, weights: list[np.ndarray]) -> None:
        self._mean = [np.zeros_like(weight) for weight in weights]
        self._square = [np.zeros_like(weight) for weight in weights]
        self._step = 0

    def update(self, weights: list[np.ndarray], gradients: list[np.ndarray], rate: float) -> None:
        self._step += 1
        for weight, gradient, mean, square in zip(weights, gradients, self._mean, self._square):
            mean += 0.1 * (gradient - mean)
            square += 0.001 * (gradient ** 2 - square)
            corrected_mean = mean / (1 - 0.9 ** self._step)
            corrected_square = square / (1 - 0.999 ** self._step)
            weight -= (rate * corrected_mean / (np.sqrt(corrected_square) + 1e-8)).astype(weight.dtype)
