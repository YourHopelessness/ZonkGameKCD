# =============================================
# scripts/export_dice_rules.py
# ---------------------------------------------
#   Writes the score of every possible set of dice for the C# tests.
#   Run it with `python -m scripts.export_dice_rules` after changing the rules
# =============================================
import json
from pathlib import Path

from simulator import rules

FIXTURE_PATH = Path(__file__).resolve().parents[2] / "ZonkGame.FSM.Tests" / "Fixtures" / "dice_rules.json"


def dice_rules() -> dict[str, int]:
    """Score by dice in ascending order, for example {"15": 150}. 0 means the set is not allowed."""
    return {"".join(map(str, dice)): rules.score(dice) for dice in rules.all_rolls()}


if __name__ == "__main__":
    FIXTURE_PATH.parent.mkdir(parents=True, exist_ok=True)
    FIXTURE_PATH.write_text(json.dumps(dice_rules(), indent=0) + "\n", encoding="utf-8", newline="\n")
    print(f"Saved {FIXTURE_PATH}")
