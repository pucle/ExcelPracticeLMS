from game_modes.base import GameMode
from game_modes.classic import ClassicMode
from game_modes.pvp_1v1 import Pvp1v1Mode
from game_modes.race import RaceMode
from game_modes.self_paced import SelfPacedMode
from game_modes.survival import SurvivalMode
from game_modes.team_pk import TeamPkMode

_MODES: dict[str, GameMode] = {}


def register_mode(mode: GameMode) -> None:
    _MODES[mode.mode_id] = mode


for _m in (ClassicMode(), SelfPacedMode(), TeamPkMode(), Pvp1v1Mode(), RaceMode(), SurvivalMode()):
    register_mode(_m)


def get_mode(mode_id: str) -> GameMode:
    return _MODES.get(mode_id, _MODES["classic"])


def list_modes() -> list[dict]:
    return [{"id": m.mode_id, "name": m.display_name, "synchronous": m.is_synchronous} for m in _MODES.values()]
