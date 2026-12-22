import json
import random

import numpy as np
import pytest

from scripts.export_dice_rules import FIXTURE_PATH, dice_rules
from simulator import opening, rules
from simulator.batch import BatchGames
from simulator.game import Decision, Game, play


@pytest.mark.parametrize("dice, expected", [
    ([1], 100),
    ([5], 50),
    ([1, 5], 150),
    ([1, 1, 1], 1000),
    ([2, 2, 2, 2], 400),
    ([5, 5, 5, 5, 5], 2000),
    ([2, 2, 2, 3, 3, 3], 500),
    ([1, 2, 3, 4, 5], 500),
    ([2, 3, 4, 5, 6], 750),
    ([6, 5, 4, 3, 2, 1], 1500),
    ([1, 2, 3, 4, 5, 5], 550),
    ([1, 1, 2, 3, 4, 5], 600),
    ([2, 3, 4, 5, 5, 6], 800),
    ([], 0),
    ([2], 0),
    ([1, 2], 0),
    ([2, 3, 4, 5, 6, 6], 0),
    ([7, 7, 7], 0),
])
def test_score(dice, expected):
    assert rules.score(dice) == expected


def test_selections_include_combinations_taken_together():
    assert [s.dice for s in rules.selections([5, 2, 1, 3])] == [(1, 5), (1,), (5,)]
    assert rules.selections([2, 2, 3, 4, 6, 6]) == ()


def test_fixture_for_csharp_is_up_to_date():
    assert json.loads(FIXTURE_PATH.read_text(encoding="utf-8")) == dice_rules()


def test_bank_passes_the_turn():
    game = Game(target=1000)
    game.roll([1, 1, 5, 2, 3, 3])
    game.choose([1, 1, 5], bank=True)
    assert (game.scores, game.current, game.turn_score, game.dice) == ([250, 0], 1, 0, 6)


def test_failed_roll_loses_only_the_turn_points():
    game = Game(target=1000, scores=[300, 0])
    game.roll([1, 2, 2, 3, 3, 4])
    game.choose([1], bank=False)
    assert (game.turn_score, game.dice) == (100, 5)
    assert game.roll([2, 2, 3, 3, 4]) is None
    assert (game.scores, game.current, game.turn_score, game.dice) == ([300, 0], 1, 0, 6)


def test_all_six_dice_are_thrown_again():
    game = Game(target=5000)
    game.roll([1, 2, 3, 4, 5, 6])
    game.choose([1, 2, 3, 4, 5, 6], bank=False)
    assert (game.current, game.turn_score, game.dice) == (0, 1500, 6)


def test_game_ends_when_points_are_taken():
    game = Game(target=1000)
    game.roll([1, 1, 1, 2, 3, 3])
    game.choose([1, 1, 1], bank=True)
    assert game.winner == 0
    with pytest.raises(RuntimeError):
        game.roll()


@pytest.mark.parametrize("dice", [[], [2], [1, 1], [5]])
def test_illegal_choice_is_rejected(dice):
    game = Game(target=1000)
    game.roll([1, 2, 2, 3, 3, 4])
    with pytest.raises(ValueError):
        game.choose(dice, bank=True)


def cautious(view, roll):
    """Takes everything and stops at 300 points."""
    best = max(rules.best_selections(roll), key=lambda s: (s.score, len(s.dice)))
    return Decision(best.dice, view.turn_score + best.score >= 300)


class FixedDice:
    def __init__(self, dice):
        self._dice = iter(dice)

    def randint(self, low, high):
        return next(self._dice)


@pytest.mark.parametrize("dice, first", [
    ([6, 5, 1, 4, 4, 3], 0),
    ([1, 1, 1, 1, 1, 2], 1),
    ([6, 3, 1, 4, 4, 2, 1, 1, 1, 6, 6, 6], 1),  # 10 and 10 are thrown again
])
def test_larger_opening_sum_goes_first(dice, first):
    assert opening.first_player(FixedDice(dice)) == first


def test_opening_gives_equal_chances():
    first = opening.first_players(100_000, np.random.default_rng(0))
    assert set(first) == {0, 1}
    assert abs(first.mean() - 0.5) < 0.01


def test_play_returns_a_winner_for_both_seats():
    winners = {play((cautious, cautious), 1000, rng=random.Random(seed)) for seed in range(20)}
    assert winners == {0, 1}


def check_batch_against_single_game(batch: BatchGames, steps: int, rng: np.random.Generator):
    """Repeats every step of the batch in the single game and compares the state."""
    for _ in range(steps):
        games = [
            Game(
                batch.target,
                current=int(batch.current[i]),
                scores=[batch.target - int(left) for left in batch.left[i]],
                turn_score=int(batch.turn_score[i]),
                dice=int(batch.dice[i]),
            )
            for i in range(batch.size)
        ]
        faces_rng = np.random.Generator(type(batch.rng.bit_generator)())
        faces_rng.bit_generator.state = batch.rng.bit_generator.state
        faces = faces_rng.integers(0, 6, (batch.size, rules.DICE_COUNT)) + 1

        options = batch.roll()
        choice = np.where(options.valid, rng.random(options.valid.shape), -1).argmax(axis=1)
        bank = rng.random(batch.size) < 0.4
        finished = batch.step(choice, bank)
        winners = dict(zip(finished.games.tolist(), finished.winners.tolist()))

        for i, game in enumerate(games):
            roll = game.roll(faces[i, :game.dice].tolist())
            assert (roll is None) == options.failed[i]
            if roll is not None:
                game.choose(rules.best_selections(roll)[choice[i]].dice, bool(bank[i]))
            assert game.winner == winners.get(i)
            if game.winner is None:
                assert game.scores == [batch.target - left for left in batch.left[i]]
                assert (game.current, game.turn_score, game.dice) == (
                    batch.current[i], batch.turn_score[i], batch.dice[i])


@pytest.mark.parametrize("random_start_share", [0.0, 0.7])
def test_batch_matches_single_game(random_start_share):
    batch = BatchGames(64, 2000, random_start_share, np.random.default_rng(1))
    check_batch_against_single_game(batch, 300, np.random.default_rng(2))


def test_batch_failed_roll_share():
    """Six dice fail in 1 roll out of 32.4."""
    batch = BatchGames(200_000, rng=np.random.default_rng(3))
    assert batch.roll().failed.mean() == pytest.approx(0.0309, abs=0.002)


def test_batch_rejects_unavailable_selection():
    batch = BatchGames(100, rng=np.random.default_rng(4))
    options = batch.roll()
    last = np.full(100, options.valid.shape[1] - 1)
    assert not options.valid[:, -1].all()
    with pytest.raises(ValueError):
        batch.step(last, np.zeros(100, bool))
