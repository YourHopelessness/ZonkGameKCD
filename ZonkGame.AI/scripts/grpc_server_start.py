# =============================================
# scripts/grpc_server_start.py
# ---------------------------------------------
#   Starts the gRPC server with the trained model for the game API.
#   Run it with `python -m scripts.grpc_server_start` after `python -m scripts.train`
# =============================================
import argparse
from pathlib import Path

from grpc_services.agent import Agent
from grpc_services.zonk_servicer import start_server
from trainer.network import ValueNetwork
from trainer.self_play import TrainingConfig


def main() -> None:
    parser = argparse.ArgumentParser(description="Start the gRPC server with the Zonk model")
    parser.add_argument("--model", type=Path, default=Path("models") / f"zonk_{TrainingConfig().steps}.npz")
    parser.add_argument("--address", default="localhost:50051")
    args = parser.parse_args()
    if not args.model.is_file():
        parser.error(f"{args.model} is not found, train the model first: python -m scripts.train")

    server, port = start_server(Agent(ValueNetwork.load(args.model)), args.address)
    print(f"Model {args.model} is ready, port {port}. Press Ctrl+C to stop", flush=True)
    try:
        server.wait_for_termination()
    except KeyboardInterrupt:
        server.stop(grace=1).wait()


if __name__ == "__main__":
    main()
