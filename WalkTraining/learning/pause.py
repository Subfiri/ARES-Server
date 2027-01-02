"""Lets a run stand aside while something else needs the computer."""

import time
from pathlib import PurePath

import psutil

SHELLS = {"bash", "sh", "zsh", "pwsh", "pwsh.exe", "python", "python3"}


def running(names):
    """The first of some programs that runs, or None. A script counts by its own name and by the name of its folder and itself (tools/check.sh)."""
    wanted = {name.lower() for name in names}
    for process in psutil.process_iter(["name", "cmdline"]):
        name = (process.info["name"] or "").lower()
        if name in wanted:
            return name
        line = process.info["cmdline"] or []
        if name in SHELLS and len(line) > 1:
            script = PurePath(line[1])
            for known in (script.name.lower(), "/".join(script.parts[-2:]).lower()):
                if known in wanted:
                    return known
    return None


class Pause:
    def __init__(self, names, every=5.0):
        self._names, self._every, self._looked = names, every, 0.0

    def wanted(self):
        """What the run has to stand aside for now. Looks only every few seconds."""
        if not self._names or time.monotonic() - self._looked < self._every:
            return None
        self._looked = time.monotonic()
        return running(self._names)

    def wait(self, stopped, quiet=30.0):
        """Returns once none of them ran for a while, or the run is to end."""
        since = time.monotonic()
        while time.monotonic() - since < quiet and not stopped():
            time.sleep(self._every)
            if running(self._names):
                since = time.monotonic()
