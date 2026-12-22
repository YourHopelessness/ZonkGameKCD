# =============================================
# scripts/train.py
# ---------------------------------------------
#   Trains the model on games against itself, no server needed.
#   Run it with `python -m scripts.train`, see `--help` for the options.
#   Saves the model of every checkpoint and metrics.csv to the output folder
# =============================================
import argparse
import csv
import time
from pathlib import Path

import numpy as np

from trainer.evaluation import win_rate
from trainer.players import network_player, random_player, simple_player
from trainer.self_play import SelfPlayTrainer, TrainingConfig

CHECKPOINTS = (100, 300, 1000, 3000)


def parse_args() -> argparse.Namespace:
    defaults = TrainingConfig()
    parser = argparse.ArgumentParser(description="Train the Zonk model")
    parser.add_argument("--steps", type=int, default=defaults.steps)
    parser.add_argument("--target", type=int, default=defaults.target, help="the largest target score")
    parser.add_argument("--seed", type=int, default=defaults.seed)
    parser.add_argument("--eval-games", type=int, default=4000, help="games against each opponent")
    parser.add_argument("--output", type=Path, default=Path("models"))
    return parser.parse_args()


def main() -> None:
    args = parse_args()
    config = TrainingConfig(target=args.target, steps=args.steps, seed=args.seed)
    trainer = SelfPlayTrainer(config)
    checkpoints = {step for step in CHECKPOINTS if step < config.steps} | {config.steps}
    args.output.mkdir(parents=True, exist_ok=True)

    with open(args.output / "metrics.csv", "w", newline="", encoding="utf-8") as file:
        metrics = csv.writer(file)
        metrics.writerow(["step", "loss", "win_rate_random", "win_rate_simple", "error_simple"])
        losses = []
        training_time = 0.0

        for step in range(1, config.steps + 1):
            started = time.perf_counter()
            losses.append(trainer.step())
            training_time += time.perf_counter() - started
            if step not in checkpoints:
                continue

            trainer.network.save(args.output / f"zonk_{step}.npz")
            # The same rolls at every checkpoint. They are separate from the rolls of the training
            rng = np.random.default_rng(12345)
            player = network_player(trainer.network)
            random = win_rate(player, random_player(rng), config.target, args.eval_games, rng)
            simple = win_rate(player, simple_player(), config.target, args.eval_games, rng)
            loss = float(np.mean(losses))
            losses.clear()

            metrics.writerow([step, f"{loss:.4f}", f"{random.value:.4f}", f"{simple.value:.4f}", f"{simple.error:.4f}"])
            file.flush()
            print(f"step {step}: vs random {random}, vs simple {simple}, "
                  f"loss {loss:.3f}, training {training_time:.0f} s", flush=True)

    print(f"Models and metrics are in {args.output.resolve()}")


if __name__ == "__main__":
    main()
