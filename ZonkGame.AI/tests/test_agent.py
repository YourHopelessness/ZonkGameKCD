import grpc
import numpy as np
import pytest

from grpc_services import zonkgameservice_pb2 as pb2
from grpc_services import zonkgameservice_pb2_grpc as pb2_grpc
from grpc_services.agent import Agent, Difficulty, TurnState
from grpc_services.zonk_servicer import start_server
from simulator import rules
from simulator.batch import BatchGames
from trainer.network import ValueNetwork
from trainer.players import network_player


@pytest.fixture
def network():
    return ValueNetwork(3000, rng=np.random.default_rng(1))


def test_agent_plays_like_the_evaluated_player(network):
    """The win rates from the training are true for the real game only if the decisions are the same."""
    agent, player = Agent(network), network_player(network)
    games = BatchGames(300, 3000, 1.0, np.random.default_rng(1))
    for _ in range(20):
        states = [TurnState(3000 - int(me), 3000 - int(other), int(turn), int(dice), 3000)
                  for me, other, turn, dice in zip(games.my_left, games.opponent_left, games.turn_score, games.dice)]
        faces_rng = np.random.default_rng()
        faces_rng.bit_generator.state = games.rng.bit_generator.state
        faces = faces_rng.integers(0, 6, (games.size, rules.DICE_COUNT)) + 1
        options = games.roll()
        moves = player(games, options)

        for i, state in enumerate(states):
            roll = faces[i, :state.dice].tolist()
            dice = agent.select_dice(state, roll, Difficulty.HARD)
            assert (dice == ()) == options.failed[i]
            if not dice:
                continue
            assert dice == rules.best_selections(roll)[moves.choice[i]].dice
            after = state._replace(
                turn_score=state.turn_score + rules.score(dice), dice=rules.dice_left(state.dice, len(dice)))
            assert agent.should_continue(after, Difficulty.HARD) != moves.bank[i]
        games.step(*moves)


@pytest.mark.parametrize("difficulty", Difficulty)
def test_agent_never_misses_a_win(network, difficulty):
    agent = Agent(network, np.random.default_rng(1))
    turn = TurnState(2850, 0, 0, 6, 3000)
    for _ in range(50):
        assert rules.score(agent.select_dice(turn, [1, 5, 2, 2, 3, 3], difficulty)) == 150
        assert not agent.should_continue(turn._replace(turn_score=150, dice=4), difficulty)


def test_target_above_the_trained_one(network):
    agent = Agent(network)
    assert agent.select_dice(TurnState(0, 9900, 0, 6, 10000), [1, 5, 2, 2, 3, 4], Difficulty.HARD)


def test_grpc_server(network):
    server, port = start_server(Agent(network), "localhost:0")
    try:
        with grpc.insecure_channel(f"localhost:{port}") as channel:
            client = pb2_grpc.ZonkServiceStub(channel)
            turn = pb2.TurnState(player_score=2900, remaining_dice=2, target_score=3000,
                                 difficulty=pb2.DIFFICULTY_EASY)
            response = client.GetSelectedDices(pb2.SelectedDicesRequest(dices=[4, 1], turn=turn), timeout=5)
            assert list(response.dices) == [1]
            turn.turn_score, turn.remaining_dice = 100, 1
            assert not client.GetContinuationDecision(
                pb2.ContinuationDecisionRequest(turn=turn), timeout=5).continue_game
            with pytest.raises(grpc.RpcError) as error:
                client.GetSelectedDices(pb2.SelectedDicesRequest(dices=[1], turn=pb2.TurnState()), timeout=5)
            assert error.value.code() == grpc.StatusCode.INVALID_ARGUMENT
    finally:
        server.stop(None).wait()
