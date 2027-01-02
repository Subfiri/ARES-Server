"""The networks. The policy is built exactly as Ares.Raid.World's ArcWalkNetwork runs it; the others only exist while learning."""

import math
from functools import partial

import torch
from emote.nn.gaussian_policy import GaussianPolicyHead
from emote.nn.initialization import ortho_init_, xavier_uniform_init_
from torch import nn

POINT_VALUES = 6


def fast(values):
    """Lets a graphics card count with short numbers, which takes a tenth of the time on some. First inputs and last layers keep long ones."""
    return torch.autocast(values.device.type, dtype=torch.bfloat16, enabled=values.device.type != "cpu")


class Grouped(nn.Linear):
    """A plain linear layer that goes through a long table in pieces. On some graphics cards the backward pass over one long table takes fifty times as long."""

    PIECE = 1024

    def forward(self, values):
        rows = values.numel() // values.shape[-1]
        if values.device.type == "cpu" or rows < 2 * self.PIECE or rows % self.PIECE:
            return super().forward(values)
        pieces = values.reshape(rows // self.PIECE, self.PIECE, -1)
        made = torch.bmm(pieces, self.weight.t().expand(len(pieces), -1, -1)) + self.bias
        return made.view(*values.shape[:-1], -1)


def layers(sizes, norm=False):
    parts = []
    for read, given in zip(sizes, sizes[1:]):
        parts += [Grouped(read, given), *([nn.LayerNorm(given)] if norm else []), nn.ReLU()]
    return nn.Sequential(*parts)


class Scale(nn.Module):
    """Brings what it feels to a mean of 0 and a spread of 1, by what was felt so far. Becomes part of the first layer once saved."""

    def __init__(self, count):
        super().__init__()
        self.register_buffer("mean", torch.zeros(count))
        self.register_buffer("spread", torch.ones(count))
        self.register_buffer("square", torch.ones(count))
        self.register_buffer("seen", torch.zeros((), dtype=torch.float64))

    @torch.no_grad()
    def learn(self, values):
        self.seen += len(values)
        share = (len(values) / self.seen).float().clamp(min=1e-4)
        self.mean += (values.mean(0) - self.mean) * share
        self.square += (values.square().mean(0) - self.square) * share
        # What hardly ever changes is not blown up.
        self.spread.copy_((self.square - self.mean.square()).clamp(min=0).sqrt().clamp(min=0.05))

    def forward(self, values):
        return (values - self.mean) / self.spread


class Eyes(nn.Module):
    """Looks at each point of the ground alone, and keeps the largest of every value."""

    def __init__(self, sizes):
        super().__init__()
        self.each = layers([POINT_VALUES, *sizes])
        self.given = sizes[-1]

    def forward(self, points):
        return self.each(points.unflatten(-1, (-1, POINT_VALUES))).amax(-2)


class Policy(nn.Module):
    """What to do: the sum of eyes and feelings through some layers, then Emote's head, which draws an action around the best one."""

    def __init__(self, features, actions, point_layers, sizes, scale, spread=0.4):
        super().__init__()
        self.scale = scale
        self.eyes = Eyes(point_layers)
        self.body = layers([self.eyes.given + features, *sizes])
        self.head = GaussianPolicyHead(sizes[-1], actions)
        self.eyes.apply(ortho_init_)
        self.body.apply(ortho_init_)
        self.head.apply(partial(xavier_uniform_init_, gain=0.01))
        nn.init.constant_(self.head.log_std.bias, math.log(spread))

    def think(self, features, points):
        with fast(points):
            thought = self.body(torch.cat([self.eyes(points), self.scale(features)], -1))
        return thought.float()

    def forward(self, features, points):
        return self.head(self.think(features, points))

    def best(self, features, points):
        return torch.tanh(self.head.mean(self.think(features, points)).clamp(-5, 5))

    @torch.no_grad()
    def weights(self):
        """All weights as the raid reads them: for each layer its weights, output by output, then what it adds."""
        each = [layer for part in (self.eyes.each, self.body) for layer in part if isinstance(layer, nn.Linear)] + [self.head.mean]
        first, eyes = self.body[0], self.eyes.given
        numbers = []
        for layer in each:
            weight, added = layer.weight.detach().clone().double(), layer.bias.detach().clone().double()
            if layer is first:
                # The layer reads what is felt as it is, so it has to do the scaling.
                weight[:, eyes:] /= self.scale.spread
                added -= weight[:, eyes:] @ self.scale.mean.double()
            numbers += [weight.flatten(), added]
        return torch.cat(numbers).float().cpu().numpy()


class Critic(nn.Module):
    """How much reward is to come after an action."""

    def __init__(self, features, actions, point_layers, sizes, scale):
        super().__init__()
        self.scale = scale
        self.eyes = Eyes(point_layers)
        self.body = layers([self.eyes.given + features + actions, *sizes], norm=True)
        self.last = nn.Linear(sizes[-1], 1)

    def forward(self, action, features, points):
        with fast(points):
            # What is felt in a fall is far off everything else, and would spoil what was learned about the rest.
            thought = self.body(torch.cat([self.eyes(points), self.scale(features).clamp(-5, 5), action], -1))
        return self.last(thought.float())


class Judge(nn.Module):
    """Tells two moments in a row of a made-up walk from two of a learned one."""

    def __init__(self, values, sizes):
        super().__init__()
        self.body = layers([values, *sizes])
        self.last = nn.Linear(sizes[-1], 1)

    def forward(self, moments):
        with fast(moments):
            thought = self.body(moments)
        return self.last(thought.float())
