"""A made-up walk as a taste of how the learned one is to look, with Emote's adversarial motion prior (Peng et al. 2021, "AMP: Adversarial
Motion Priors for Stylized Physics-Based Character Control").

The made-up walk is a few curves worked out from the recipe's round numbers: how long a cycle takes, when each foot steps, how long it
stands and how high it lifts, how high the body is and how it bobs and leans. It knows nothing of weight. A judge learns to tell it from
the learned walk by where the feet are and how the body moves at two moments in a row, and who learns is rewarded for fooling it.
"""

import math

import torch
from emote.algorithms.amp import AMPReward, DiscriminatorLoss

from field import FEET, FEET_UNIT, UP, VELOCITY, VELOCITY_UNIT
from networks import Judge

# The judge sees how upright the body is, how it moves, and where its feet are from it: nothing that tells which way it goes in the world.
SEEN = [UP.stop - 1, *range(VELOCITY.start, VELOCITY.stop), *range(FEET.start, FEET.stop)]


class MadeUpWalk:
    """Moments of the made-up walk, in the order of SEEN."""

    def __init__(self, style, speeds, feet, step, device):
        self.style, self.speeds, self.step, self.device = style, speeds, step, device
        # Where the feet are from the body while it stands, in centimetres, and what the recipe says of each: its feet are in the order of the body's legs.
        self.rest = feet.to(device)
        self.after, self.stands, self.lifts = (torch.tensor([foot[name] for foot in style["feet"]], device=device) for name in ("after", "stands", "lifts"))
        many = self.pair(65536)[0]
        # What the made-up walk never does, such as swaying aside, is not blown up into something the judge looks at alone: 30 centimetres, or that much a second, count as one.
        least = torch.full((len(SEEN),), 0.06, device=device)
        least[0] = 0.02
        self.mean, self.spread = many.mean(0), torch.maximum(many.std(0), least)

    def pair(self, size):
        """Two moments a decision apart, of walks that all differ a little."""
        def about(value, share):
            return value * (1 + share * (2 * torch.rand(size, 1, device=self.device) - 1))

        style = self.style
        walk = {
            "phase": torch.rand(size, 1, device=self.device),
            "speed": self.speeds[0] + (self.speeds[1] - self.speeds[0]) * torch.rand(size, 1, device=self.device),
            "cycle": about(style["cycle"], 0.08), "height": about(style["height"], 0.03), "bob": about(style["bob"], 0.3), "lift": about(1.0, 0.2),
            "pitch": style["pitch"] + 2 * (2 * torch.rand(size, 1, device=self.device) - 1), "roll": style["roll"] + 2 * (2 * torch.rand(size, 1, device=self.device) - 1),
            "rest": self.rest[None, :, :2] + 15 * (2 * torch.rand(size, len(self.rest), 2, device=self.device) - 1),
        }
        return self.moment(walk, 0.0), self.moment(walk, self.step)

    def moment(self, walk, time):
        small = 1 / 60
        place, before = self.body(walk, time), self.body(walk, time - small)
        phase = walk["phase"] + time / walk["cycle"]
        passed = (phase - self.after) % 1
        # While a foot stands the body goes over it at its speed; then it swings forward by as much, and is highest halfway.
        stride = walk["speed"] * walk["cycle"] * self.stands
        swung = ((passed - self.stands) / (1 - self.stands)).clamp(0, 1)
        stood = (passed / self.stands).clamp(0, 1)
        ahead = stride * torch.where(passed < self.stands, 0.5 - stood, swung - torch.sin(2 * math.pi * swung) / (2 * math.pi) - 0.5)
        up = walk["lift"] * self.lifts * torch.sin(math.pi * swung).square()
        feet = torch.stack([walk["rest"][..., 0] + ahead, walk["rest"][..., 1], up - place[:, 2:]], -1)
        turned = self.turned(walk, phase)
        velocity = ((place - before) / small).unsqueeze(1)
        return torch.cat([turned[:, 2, 2:3], (velocity @ turned).flatten(1) / VELOCITY_UNIT, (feet @ turned).flatten(1) / FEET_UNIT], 1)

    def body(self, walk, time):
        phase = walk["phase"] + time / walk["cycle"]
        # It is lowest when a pair of feet has carried it for half of the time it stands, and highest when they let go.
        high = walk["height"] - walk["bob"] * torch.cos(4 * math.pi * (phase - self.stands.mean() / 2))
        return torch.cat([walk["speed"] * time, torch.zeros_like(high), high], 1)

    def turned(self, walk, phase):
        """The body's axes in the world, as columns: ahead, right and up. It leans, and rocks a little with every step."""
        wave = torch.sin(2 * math.pi * phase) * self.style["rock"]
        (pitch, roll) = (torch.deg2rad(walk["pitch"] + torch.cos(4 * math.pi * phase) * self.style["rock"]).squeeze(1), torch.deg2rad(walk["roll"] + wave).squeeze(1))
        zero = torch.zeros_like(pitch)
        ahead = torch.stack([pitch.cos(), zero, pitch.sin()], 1)
        right = torch.stack([pitch.sin() * roll.sin(), roll.cos(), -pitch.cos() * roll.sin()], 1)
        return torch.stack([ahead, right, torch.linalg.cross(ahead, right)], 2)

    def scaled(self, values):
        return ((values - self.mean) / self.spread).clamp(-8, 8)


class Taste(AMPReward):
    """Emote's reward for looking like the made-up walk, less of it where that walk doesn't fit."""

    def begin_batch(self, observation, next_observation, rewards, styled):
        all_of_it = super().begin_batch(observation, next_observation, rewards)[self.data_group]["rewards"]
        return {self.data_group: {"rewards": rewards + (all_of_it - rewards) * styled}}


class Style:
    """The judge, and what goes into Emote's Trainer for it."""

    def __init__(self, style, walk, device):
        self.walk, self.size = walk, style.get("batch", 2048)
        self.judge = Judge(2 * len(SEEN), style.get("layers", [256, 128])).to(device)
        optimizer = torch.optim.AdamW(self.judge.parameters(), lr=style.get("rate", 1e-4), weight_decay=1e-3, fused=device.type == "cuda")

        # A walk worked out by formulas is smoother than any body can move. Without some blur the judge knows it by that alone, and has nothing to teach.
        blur = style.get("blur", 0.2)

        def seen(features):
            return walk.scaled(features[:, SEEN])

        def blurred(values):
            return values + blur * torch.randn_like(values)

        # The reward comes before everything that reads it.
        self.reward = Taste(self.judge, seen, style["weight"], 1, "features", "default")
        self.loss = DiscriminatorLoss(self.judge, lambda made: blurred(walk.scaled(made)), lambda learned: blurred(seen(learned)), style.get("gradient", 5.0), optimizer, None, 10.0)
        self._scalar_gradient()

    def batches(self, drawn):
        first, second = self.walk.pair(self.size)
        made = {"observation": {"features": first}, "next_observation": {"features": second}, "batch_size": self.size}
        # It is only compared where the made-up walk fits. The little that is added keeps this going while nobody is there.
        rows = torch.multinomial((drawn["styled"][:, 0] == 1).float() + 1e-6, self.size, replacement=True)
        learned = {name: {"features": drawn[name]["features"][rows]} for name in ("observation", "next_observation")}
        return {"imitation_batch": made, "policy_batch": {**learned, "batch_size": self.size}}

    @staticmethod
    def _scalar_gradient():
        """Emote works out the judge's gradient output by output. As each depends on its own input alone, the sum has the same one, hundreds of times faster."""
        import emote.algorithms.amp as amp

        def gradient_loss(output, given):
            slope, = torch.autograd.grad(output.sum(), given, create_graph=True)
            return slope.square().sum(1).mean()

        amp.gradient_loss_function = gradient_loss
