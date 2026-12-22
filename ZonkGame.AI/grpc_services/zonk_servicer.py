# =============================================
# grpc_services/zonk_servicer.py - gRPC server for the decisions of the model
# =============================================
from __future__ import annotations

from concurrent import futures

import grpc

from grpc_services import zonkgameservice_pb2 as pb2
from grpc_services import zonkgameservice_pb2_grpc as pb2_grpc
from grpc_services.agent import Agent, Difficulty, TurnState

DIFFICULTIES = {
    pb2.DIFFICULTY_UNSPECIFIED: Difficulty.HARD,
    pb2.DIFFICULTY_EASY: Difficulty.EASY,
    pb2.DIFFICULTY_MEDIUM: Difficulty.MEDIUM,
    pb2.DIFFICULTY_HARD: Difficulty.HARD,
}


class ZonkServiceServicer(pb2_grpc.ZonkServiceServicer):
    def __init__(self, agent: Agent) -> None:
        self._agent = agent

    def GetSelectedDices(self, request, context):
        try:
            turn, difficulty = _read_turn(request.turn)
            dice = self._agent.select_dice(turn, request.dices, difficulty)
        except ValueError as error:
            context.abort(grpc.StatusCode.INVALID_ARGUMENT, str(error))
        return pb2.SelectedDicesResponse(dices=dice)

    def GetContinuationDecision(self, request, context):
        try:
            turn, difficulty = _read_turn(request.turn)
            continue_game = self._agent.should_continue(turn, difficulty)
        except ValueError as error:
            context.abort(grpc.StatusCode.INVALID_ARGUMENT, str(error))
        return pb2.ContinuationDecisionResponse(continue_game=continue_game)


def _read_turn(turn: pb2.TurnState) -> tuple[TurnState, Difficulty]:
    if turn.difficulty not in DIFFICULTIES:
        raise ValueError(f"Unknown difficulty {turn.difficulty}")
    state = TurnState(
        turn.player_score, turn.opponent_score, turn.turn_score, turn.remaining_dice, turn.target_score)
    return state, DIFFICULTIES[turn.difficulty]


def start_server(agent: Agent, address: str) -> tuple[grpc.Server, int]:
    """Starts the server and returns it with the port it listens to."""
    # One worker: a decision takes less than a millisecond, and the random generator is not thread-safe
    server = grpc.server(futures.ThreadPoolExecutor(max_workers=1))
    pb2_grpc.add_ZonkServiceServicer_to_server(ZonkServiceServicer(agent), server)
    port = server.add_insecure_port(address)
    server.start()
    return server, port
