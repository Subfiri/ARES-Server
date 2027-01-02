"""What happened lately, kept on the GPU: one row for each decision everybody took, over and over. Gives batches as Emote's Trainer reads them."""

import torch


class Memory:
    def __init__(self, rows, field, device):
        self.rows, self.count, self.device = rows, field.count, device
        half = torch.float16 if device.type != "cpu" else torch.float32
        self._felt = torch.empty(rows, field.count, field.features, dtype=half, device=device)
        self._seen = torch.empty(rows, field.count, field.seen.shape[1], dtype=half, device=device)
        self._actions = torch.empty(rows, field.count, field.actions, dtype=half, device=device)
        self._rewards = torch.empty(rows, field.count, device=device)
        self._goes_on = torch.empty(rows, field.count, device=device)
        self._styled = torch.empty(rows, field.count, device=device)
        self._counts = torch.zeros(rows, field.count, dtype=torch.bool, device=device)
        self._next = 0
        self.filled = 0

    def add(self, felt, seen, styled):
        """A new moment, and how much it is to look like the made-up walk there; what was decided, and what came of it, follows with end()."""
        row = self._next
        self._felt[row], self._seen[row], self._styled[row] = felt, seen, styled
        self._counts[row] = False

    def end(self, actions, rewards, goes_on, counts):
        """What was decided at the newest moment, the reward, whether anything can come after (1) or it fell (0), and whether that decision counted at all."""
        row = self._next
        self._actions[row], self._rewards[row], self._goes_on[row], self._counts[row] = actions, rewards, goes_on, counts
        self._next = (row + 1) % self.rows
        self.filled = min(self.filled + 1, self.rows - 1)

    def sample(self, size):
        """A batch. The newest moment has no next one yet, so it is never drawn."""
        back = torch.randint(1, self.filled + 1, (size,), device=self.device)
        rows = (self._next - back) % self.rows
        who = torch.randint(0, self.count, (size,), device=self.device)

        # A decision that did not count is where one try ends and the next begins. Another one is drawn, and not the one before it, or falls would come up twice as often as they happen.
        other = (self._next - torch.randint(1, self.filled + 1, (size,), device=self.device)) % self.rows
        rows = torch.where(self._counts[rows, who], rows, other)
        counts = self._counts[rows, who].float().unsqueeze(1)
        after = (rows + 1) % self.rows
        return {
            "observation": {"features": self._felt[rows, who].float(), "points": self._seen[rows, who].float()},
            "next_observation": {"features": self._felt[after, who].float(), "points": self._seen[after, who].float()},
            "actions": self._actions[rows, who].float(),
            "rewards": self._rewards[rows, who].unsqueeze(1) * counts,
            "masks": self._goes_on[rows, who].unsqueeze(1),
            "styled": self._styled[rows, who].unsqueeze(1),
            "batch_size": size,
        }
