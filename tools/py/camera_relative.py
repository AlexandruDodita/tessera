"""Task 002 diagram: camera-relative rendering. The CPU keeps world positions in double; the GPU only gets
offsets from the camera, which are small and fit a float without losing precision.

Run: uv run --project tools/py python tools/py/camera_relative.py  (writes docs/tasks/img/002-camera-relative.png)
"""

from pathlib import Path

import matplotlib

matplotlib.use("Agg")
import matplotlib.pyplot as plt
import numpy as np
from matplotlib.patches import Polygon, Rectangle

OUT = Path(__file__).resolve().parents[2] / "docs/tasks/img/002-camera-relative.png"
INK, MUTED, GROUND = "#222222", "#555555", "#b9a27a"
CUBE, CAMERA, OFFSET = "#e040e0", "#2c6fbb", "#c0392b"

BASE_X = 1_000_000  # world X of the left edge of the picture
CAM = np.array([0.3, 1.8])  # camera, side view (X, Y), relative to BASE_X
CUBE_ORIGIN = np.array([2.0, 0.0])
OFFSET_TEXT = "offset = cube - camera\n= (1.7, -1.8, 0)"


def draw(ax, shift, title, xlabel_fmt, cam_label, cube_label, footer):
    cam, cube = CAM - shift, CUBE_ORIGIN - shift
    ax.add_patch(Rectangle((-1 - shift[0], -0.6 - shift[1]), 6, 0.6, color=GROUND, alpha=0.35, lw=0))
    ax.add_patch(Rectangle(cube, 1, 1, facecolor=CUBE, edgecolor=INK, lw=1.3))
    look = (cube + 0.5 - cam) / np.linalg.norm(cube + 0.5 - cam)
    side = np.array([-look[1], look[0]])
    ax.add_patch(Polygon([cam, cam + 0.55 * look + 0.22 * side, cam + 0.55 * look - 0.22 * side],
                         facecolor=CAMERA, edgecolor=INK, lw=1))
    ax.plot(*cam, "o", color=INK, ms=4)
    ax.annotate("", cube, cam, arrowprops=dict(arrowstyle="-|>", color=OFFSET, lw=2, shrinkA=4, shrinkB=0))
    mid = (cam + cube) / 2
    ax.text(mid[0] - 0.12, mid[1] - 0.25, OFFSET_TEXT, color=OFFSET, fontsize=10, ha="right", va="top")
    ax.text(cam[0], cam[1] + 0.3, cam_label, ha="center", fontsize=10, color=CAMERA)
    ax.text(cube[0] + 0.5, cube[1] + 1.12, cube_label, ha="center", fontsize=10, color=INK)

    xmin, ymin = -0.6 - shift[0], -0.6 - shift[1]
    xticks = np.arange(np.ceil(xmin), xmin + 5) + 0.0  # + 0.0 turns -0 into 0
    yticks = np.arange(np.ceil(ymin), ymin + 3.5) + 0.0
    ax.set_xticks(xticks, [xlabel_fmt(t) for t in xticks], fontsize=8.5, color=MUTED)
    ax.set_yticks(yticks, [f"{t:g}" for t in yticks], fontsize=8.5, color=MUTED)
    for s in ("top", "right"):
        ax.spines[s].set_visible(False)
    ax.set_xlim(xmin, xmin + 5)
    ax.set_ylim(ymin, ymin + 3.5)
    ax.set_aspect("equal")
    ax.set_xlabel("X", color=MUTED)
    ax.set_ylabel("Y (up)", color=MUTED)
    ax.set_title(title, fontsize=12, color=INK)
    ax.text(0.5, -0.2, footer, transform=ax.transAxes, ha="center", va="top", fontsize=9.5, color=INK)


fig, (left, right) = plt.subplots(1, 2, figsize=(13, 5.6), dpi=150)
draw(left, np.zeros(2), "On the CPU: world positions in double",
     lambda t: f"{BASE_X + t:,.0f}".replace(",", " "),
     "camera (1 000 000.3, 1.8, 0)", "cube origin (1 000 002, 0, 0)",
     "Subtract in double, then cast the result to float.\n"
     "A float has about 7 digits: near 1 000 000 the next float is 0.0625 away,\n"
     "so sending these big numbers to the GPU would make the cube shake.")
draw(right, CAM, "On the GPU: everything relative to the camera",
     lambda t: f"{t:g}",
     "camera at (0, 0, 0)\nview matrix only rotates", "vertex = local position\n(0..1) + offset",
     "Small numbers, full precision. The shader adds the offset\n"
     "to each vertex, then multiplies by view x projection.")
fig.tight_layout()
OUT.parent.mkdir(parents=True, exist_ok=True)
fig.savefig(OUT, facecolor="white", bbox_inches="tight")
print(OUT)
