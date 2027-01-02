"""What earns a learning ARC something and what costs it something, for each decision. A recipe says how much each counts.

The kinds of rewards are those legged robots usually learn with: following an order of speed through a bell curve, and costs for
falling, effort, hard landings, jerky joints, sliding feet and touching the ground with the body (Hwangbo et al. 2019, "Learning agile
and dynamic motor skills for legged robots"; Rudin et al. 2021, "Learning to walk in minutes"). The sizes are ours.
"""

import torch

from field import BEGAN, FELL, SPIN, TOUCHES, UP, VELOCITY, VELOCITY_UNIT


class Rewards:
    def __init__(self, names, seconds):
        self._at, self._seconds, self._air, self._since = names, seconds, None, None

    def steps(self, felt, states, goes):
        """Two rewards for each foot that lands. They say nothing about which foot, how high or when.

        The first one is for how much longer than a third of a second it was in the air, up to two thirds. The second one makes hurried
        steps cost something: when it landed less than 1.2 seconds after it did before, however long of that it stood.
        """
        stands = felt[:, TOUCHES] > 0
        if self._air is None:
            self._air, self._since = torch.zeros_like(felt[:, TOUCHES]), torch.full_like(felt[:, TOUCHES], torch.nan)
        landed = stands & (self._air > 0)
        steps = torch.where(landed, (self._air - 0.33).clamp(max=0.33), 0)
        # Nobody knows when it landed before the first time.
        calm = torch.where(landed & self._since.isfinite(), (self._since - 1.2).clamp(-0.6, 0), 0)
        began = (states == BEGAN).unsqueeze(1)
        self._air = torch.where(stands | began, 0, self._air + self._seconds)
        self._since = torch.where(began, torch.nan, torch.where(landed, 0, self._since) + self._seconds)
        return {"steps": steps.sum(1) * goes, "calm": calm.sum(1) * goes}

    def parts(self, reports, states, felt, actions, before):
        """Every kind of reward by its name, one value for each ARC, before it is weighted. Costs count from 0 on, with a minus."""
        def told(name):
            return reports[:, self._at[name]]

        wanted, along, aside = told("wanted"), told("along"), told("aside")
        goes = wanted > 0
        off = torch.where(goes, along - wanted, along)
        return {
            # 1 at the speed it was told, and a little for getting nearer to it from far off.
            "speed": torch.exp(-(off / 60).square()) * 0.75 + 0.25 * torch.where(goes, (along / wanted.clamp(min=1)).clamp(-1, 1), torch.exp(-along / 200)),
            # The share of the speed it was told that it has, so that the first slow steps already count.
            "pace": torch.where(goes, (along / wanted.clamp(min=1)).clamp(-1, 1), 0),
            **self.steps(felt, states, goes),
            # How full the strides are that end now: nothing for less than six tenths of a full one, and a quarter for eight tenths. Otherwise
            # many short ones would be worth nearly as much as one that is full.
            "stride": ((reports[:, self._at["firstStride"]:self._at["firstStride"] + 4] - 0.6).clamp(min=0) / 0.4).square().sum(1),
            "aside": -(aside / 100).square().clamp(max=9),
            "facing": told("facing"),
            "alive": torch.ones_like(wanted),
            "fell": -(states == FELL).float(),
            "work": -told("work") / 100,
            "pull": -told("pull"),
            "landing": -told("landing").clamp(max=10),
            "jerk": -(actions - before).square().mean(1),
            "extreme": -(actions.abs() - 0.8).clamp(min=0).square().mean(1),
            "slide": -told("slide") / 100,
            "scrape": -told("scrape"),
            "tilt": -felt[:, UP][:, :2].square().sum(1),
            "sway": -felt[:, SPIN].square().sum(1),
            "rise": -(felt[:, VELOCITY][:, 2] * VELOCITY_UNIT / 100).square(),
            # Its middle nearer to its lowest foot than it stands.
            "crouch": -(1 - told("height")).clamp(min=0).square(),
            # Its middle nearer to or farther from its lowest foot than it stands: nobody walks on stilts.
            "height": -(1 - told("height")).square().clamp(max=1),
            # Standing on all feet, as they are at rest.
            "still": -torch.where(goes, 0.0, actions.square().mean(1)),
        }

    def total(self, parts, weights):
        unknown = set(weights) - set(parts)
        if unknown:
            raise ValueError(f"The recipe rewards what there is not: {', '.join(sorted(unknown))}")
        return sum(parts[name] * weight for name, weight in weights.items())
