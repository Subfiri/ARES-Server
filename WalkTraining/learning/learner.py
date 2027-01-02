"""Emote's Soft Actor-Critic, put together for a walk."""

import copy

import torch
from emote.algorithms.sac import AlphaLoss, PolicyLoss, QLoss, QTarget
from emote.trainer import Trainer

from networks import Critic, Policy, Scale
from style import MadeUpWalk, Style


class Target(QTarget):
    """Emote's, without keeping what only backward passes need."""

    def begin_batch(self, next_observation, rewards, masks):
        with torch.no_grad():
            return super().begin_batch(next_observation, rewards, masks)


class Improve(PolicyLoss):
    """Emote's, without working out how the critics would have to change, which nobody asks for here."""

    def loss(self, observation):
        critics = [*self.q1.parameters(), *self.q2.parameters()]
        for weight in critics:
            weight.requires_grad_(False)
        try:
            return super().loss(observation)
        finally:
            for weight in critics:
                weight.requires_grad_(True)


class Learner:
    def __init__(self, recipe, field, device):
        learning, lesson = recipe["learning"], {"pointLayers": [32, 64], "layers": [512, 256, 128], **recipe.get("lesson", {})}
        self.device, self.size = device, learning["batch"]
        scale = Scale(field.features)
        sizes = learning.get("criticLayers", [512, 512, 256])
        self.policy = Policy(field.features, field.actions, lesson["pointLayers"], lesson["layers"], scale, learning.get("spread", 0.4)).to(device)
        # What is kept as the walk: the average of the last networks. The newest one is a little different, for better or worse, after every batch.
        self.average, self._newest = copy.deepcopy(self.policy), 1 - learning.get("average", 0.9995)
        self.critics = [Critic(field.features, field.actions, lesson["pointLayers"], sizes, scale).to(device) for _ in range(2)]
        self.ln_alpha = torch.tensor(learning.get("alpha", 0.01), device=device).log().requires_grad_(True)
        rate = learning.get("rate", 3e-4)

        def adam(parameters, rate=rate):
            return torch.optim.AdamW(parameters, lr=rate, weight_decay=learning.get("decay", 1e-3), betas=(0.9, 0.95), fused=device.type == "cuda")

        self.target = Target(pi=self.policy, ln_alpha=self.ln_alpha, q1=self.critics[0], q2=self.critics[1], gamma=learning["gamma"], target_q_tau=learning["tau"], use_terminal_masking=True)
        # The slow copies follow the weights alone. What they feel has to be scaled as for everybody else, or they judge nonsense.
        self.target.q1t.scale = self.target.q2t.scale = scale
        self.losses = [
            *(QLoss(name=f"q{index}", q=critic, opt=adam(critic.parameters()), max_grad_norm=learning.get("mostGradient", 10.0)) for index, critic in enumerate(self.critics, 1)),
            Improve(pi=self.policy, ln_alpha=self.ln_alpha, q=self.critics[0], q2=self.critics[1], opt=adam(self.policy.parameters()), max_grad_norm=learning.get("mostGradient", 10.0)),
            AlphaLoss(pi=self.policy, ln_alpha=self.ln_alpha, opt=torch.optim.Adam([self.ln_alpha], lr=learning.get("alphaRate", 3e-4)), n_actions=field.actions,
                      t_entropy=float(learning.get("entropy", -1.0) * field.actions)),
        ]

        self.style = None
        if style := recipe.get("style"):
            speeds = [recipe["phases"][-1]["exercise"][name] for name in ("slowest", "fastest")]
            self.style = Style(style, MadeUpWalk(style, speeds, field.resting_feet(), field.seconds, device), device)

    def train(self, batches):
        judged = [self.style.reward, self.style.loss] if self.style else []
        Trainer([*judged, self.target, *self.losses], batches).train()

    def batch(self, memory):
        made = memory.sample(self.size)
        return {"default": made, "batch_size": made["batch_size"], **(self.style.batches(made) if self.style else {})}

    @torch.no_grad()
    def learned(self):
        """After every batch."""
        torch._foreach_lerp_(list(self.average.parameters()), list(self.policy.parameters()), self._newest)

    def walk(self):
        """The weights of the walk, as the raid reads them."""
        self.average.scale.load_state_dict(self.policy.scale.state_dict())
        return self.average.weights()

    @torch.no_grad()
    def act(self, felt, seen):
        return self.policy(felt, seen)[0]

    def numbers(self):
        """What Emote noted last."""
        known = {"entropy": (self.losses[3], "training/entropy"), "alpha": (self.losses[3], "training/alpha_value"), "q": (self.target, "training/q_target"),
                 "q loss": (self.losses[0], "loss/q1_loss"), "q gradient": (self.losses[0], "loss/q1_gradient_norm"), "policy gradient": (self.losses[2], "loss/policy_gradient_norm")}
        if self.style:
            known |= {"style": (self.style.reward, "amp/unscaled_style_reward"), "judge of made-up": (self.style.loss, "amp/predict/positive_samples_mean"),
                      "judge of learned": (self.style.loss, "amp/predict/negative_samples_mean")}
        return {name: float(f"{float(log.scalar_logs[key]):.4g}") for name, (log, key) in known.items() if key in log.scalar_logs}

    def _modules(self):
        return {"policy": self.policy, "average": self.average, "q1": self.critics[0], "q2": self.critics[1], "q1 target": self.target.q1t, "q2 target": self.target.q2t,
                **({"judge": self.style.judge} if self.style else {})}

    def state(self):
        return {"networks": {name: module.state_dict() for name, module in self._modules().items()}, "ln_alpha": self.ln_alpha.detach(),
                "optimizers": [loss.optimizer.state_dict() for loss in self._learning()]}

    def _learning(self):
        return [*self.losses, *([self.style.loss] if self.style else [])]

    def load(self, state):
        for name, module in self._modules().items():
            # A walk that is learned on with a judge may come from a run without one.
            kept = state["networks"].get(name, state["networks"]["policy"] if name == "average" else None)
            if kept is not None:
                module.load_state_dict(kept)
        with torch.no_grad():
            self.ln_alpha.copy_(state["ln_alpha"])
        for loss, kept in zip(self._learning(), state["optimizers"]):
            # It also brings back how fast it learned. What the recipe says now counts.
            rates = [group["lr"] for group in loss.optimizer.param_groups]
            loss.optimizer.load_state_dict(kept)
            for group, rate in zip(loss.optimizer.param_groups, rates):
                group["lr"] = rate
