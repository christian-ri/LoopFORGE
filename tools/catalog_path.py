"""Resolve the same private per-user catalog directory as PanelLibrary."""
import os
from pathlib import Path
import sys


def catalog_directory():
    override = os.environ.get("LOOPFORGE_PANEL_CATALOG")
    if override:
        path = Path(override).absolute()
        if path.name != "panels.json.gz":
            raise ValueError("LOOPFORGE_PANEL_CATALOG must point to panels.json.gz")
        return path.parent
    if sys.platform == "darwin":
        root = Path.home() / "Library" / "Application Support"
    elif os.name == "nt":
        root = Path(os.environ["LOCALAPPDATA"])
    else:
        root = Path(os.environ.get("XDG_DATA_HOME") or Path.home() / ".local/share")
    return root / "LoopFORGE" / "artifacts" / "catalog"
