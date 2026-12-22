import numpy as np
import pytest

from simulator.batch import BatchGames
from trainer.evaluation import win_rate
from trainer.network import ValueNetwork
from trainer.players import move_values, network_player, random_player, simple_player
from trainer.self_play import SelfPlayTrainer, TrainingConfig

POSITION = tuple(np.array(x) for x in ([3000, 400, 1500], [2000, 3000, 50], [0, 350, 600], [6, 2, 3]))


def test_gradients_match_numeric_ones():
    network = ValueNetwork(3000, hidden=8, rng=np.random.default_rng(1))
    network.weights = [weight.astype(np.float64) for weight in network.weights]
    expected = np.array([0.2, 0.9, 0.5])
    gradients, _ = network.gradients(*POSITION, expected)

    for weight, gradient in zip(network.weights, gradients):
        index = np.unravel_index(np.abs(gradient).argmax(), gradient.shape)
        losses = []
        for shift in (1e-5, -2e-5):
            weight[index] += shift
            losses.append(network.gradients(*POSITION, expected)[1])
        weight[index] += 1e-5
        assert gradient[index] == pytest.approx((losses[0] - losses[1]) / 2e-5, rel=1e-3)


def test_saved_network_gives_the_same_values(tmp_path):
    network = ValueNetwork(3000, rng=np.random.default_rng(1))
    network.save(tmp_path / "model.npz")
    loaded = ValueNetwork.load(tmp_path / "model.npz")
    assert loaded.target == 3000
    np.testing.assert_array_equal(loaded.predict(*POSITION), network.predict(*POSITION))


def test_move_values_look_from_the_right_side():
    games = BatchGames(500, 1000, 1.0, np.random.default_rng(1))
    network = ValueNetwork(1000, rng=np.random.default_rng(2))
    options = games.roll()
    values = move_values(network, games.my_left, games.opponent_left, options)

    assert (values.bank[options.wins] == 1).all()
    assert (values.bank[~options.valid] == -1).all() and (values.risk[~options.valid] == -1).all()
    game = np.flatnonzero(options.valid[:, 0] & ~options.wins[:, 0])[0]
    me, opponent = games.my_left[[game]], games.opponent_left[[game]]
    points, dice = options.turn_score[[game], 0], options.dice[[game], 0]
    assert values.bank[game, 0] == pytest.approx(
        1 - network.predict(opponent, me - points, np.array([0]), np.array([6]))[0], abs=1e-6)
    assert values.risk[game, 0] == pytest.approx(network.predict(me, opponent, points, dice)[0], abs=1e-6)


def test_win_rate_is_even_for_equal_players():
    result = win_rate(simple_player(), simple_player(), 2000, 4000, np.random.default_rng(1))
    assert result.value == pytest.approx(0.5, abs=0.03)


def test_short_training_beats_random_player():
    """A few seconds are enough to see that the network learns."""
    trainer = SelfPlayTrainer(TrainingConfig(target=1000, steps=300, games=512))
    rng = np.random.default_rng(1)
    for _ in range(300):
        trainer.step()
    result = win_rate(network_player(trainer.network), random_player(rng), 1000, 1000, rng)
    assert result.value > 0.75
