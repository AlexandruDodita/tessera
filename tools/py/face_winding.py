"""Task 003 diagram: one block's +Z face, its 4 corners and their counter-clockwise order.

Run: uv run --project tools/py python tools/py/face_winding.py  (writes docs/tasks/img/003-face-winding.png)
"""

from pathlib import Path

import matplotlib

matplotlib.use("Agg")
import matplotlib.pyplot as plt
import numpy as np
from matplotlib.patches import FancyArrowPatch, Polygon
from mpl_toolkits.mplot3d.art3d import Poly3DCollection

OUT = Path(__file__).resolve().parents[2] / "docs/tasks/img/003-face-winding.png"
INK, MUTED, GRID = "#222222", "#555555", "#9a9a9a"
FACE, TRI1, TRI2, NORMAL = "#cfe3f7", "#8fbbe8", "#f3c08c", "#c0392b"

# The +Z face of block (x, y, z), counter-clockwise seen from outside (from +Z, looking back along -Z).
FACE_CORNERS = [(0, 0, 1), (1, 0, 1), (1, 1, 1), (0, 1, 1)]
LABELS = ["v0 (x, y, z+1)", "v1 (x+1, y, z+1)", "v2 (x+1, y+1, z+1)", "v3 (x, y+1, z+1)"]


def to_mpl(p):
    """Tessera (right-handed, +Y up) to matplotlib 3D (+Z up): (x, y, z) -> (x, -z, y). Keeps handedness."""
    x, y, z = p
    return np.array([x, -z, y], dtype=float)


def draw_block(ax):
    cube = [(x, y, z) for x in (0, 1) for y in (0, 1) for z in (0, 1)]
    for a in cube:
        for b in cube:
            if a < b and sum(abs(i - j) for i, j in zip(a, b)) == 1:
                hidden = (0, 0, 0) in (a, b)
                ax.plot(*zip(to_mpl(a), to_mpl(b)), color=GRID, lw=1.2, ls=(0, (3, 2)) if hidden else "-", zorder=1)
    ax.add_collection3d(Poly3DCollection([[to_mpl(c) for c in FACE_CORNERS]], facecolor=FACE, edgecolor=INK, lw=1.8, zorder=2))

    offsets = [(-0.04, 0, -0.16), (0.06, 0, -0.1), (0.06, 0, 0.07), (-0.06, 0, 0.07)]
    for corner, label, offset, ha in zip(FACE_CORNERS, LABELS, offsets, ["right", "left", "left", "right"]):
        p = to_mpl(corner)
        ax.scatter(*p, color=INK, s=18, depthshade=False, zorder=3)
        ax.text(*(p + offset), label, fontsize=9, ha=ha, color=INK, zorder=3)

    centre, tip = to_mpl((0.5, 0.5, 1)), to_mpl((0.5, 0.5, 1.65))
    ax.quiver(*centre, *(tip - centre), color=NORMAL, lw=2.2, arrow_length_ratio=0.18, zorder=5)
    ax.text(*to_mpl((0.4, 0.62, 1.65)), "outward\nnormal (+Z)", color=NORMAL, fontsize=9, ha="right", zorder=5)

    # Axis directions, drawn beside the cube.
    o = (2.0, 0.45, 0.2)
    for d, name in [((0.6, 0, 0), "+X"), ((0, 0.6, 0), "+Y (up)"), ((0, 0, 0.6), "+Z")]:
        start, end = o, tuple(np.add(o, d))
        a, b = to_mpl(start), to_mpl(end)
        ax.quiver(*a, *(b - a), color=MUTED, lw=1.2, arrow_length_ratio=0.15, zorder=4)
        ax.text(*(b + (b - a) * 0.15), name, fontsize=9, color=MUTED, ha="center", zorder=4)

    ax.set_xlim(-0.5, 2.6)
    ax.set_ylim(-2.1, 0.2)
    ax.set_zlim(-0.5, 1.5)
    ax.set_box_aspect((3.1, 2.3, 2.0))
    ax.view_init(elev=22, azim=-58)
    ax.set_axis_off()
    ax.set_title("Block (x, y, z) fills x..x+1, y..y+1, z..z+1.\nIts +Z face is the shaded one.", fontsize=11, color=INK)


def ccw_arrow(ax, centre, radius):
    """Quarter-turn arrow from east to north of centre: counter-clockwise."""
    cx, cy = centre
    ax.add_patch(FancyArrowPatch((cx + radius, cy), (cx, cy + radius), connectionstyle="arc3,rad=0.45",
                                 arrowstyle="-|>", mutation_scale=12, color=INK, lw=1.2))


def draw_face(ax):
    pts = np.array([c[:2] for c in FACE_CORNERS], dtype=float)
    ax.add_patch(Polygon(pts[[0, 1, 2]], facecolor=TRI1, edgecolor=INK, lw=1.5))
    ax.add_patch(Polygon(pts[[0, 2, 3]], facecolor=TRI2, edgecolor=INK, lw=1.5))
    ax.plot(*pts[[0, 2]].T, color=INK, lw=1.2, ls="--")

    ax.text(0.7, 0.27, "triangle 1\nv0, v1, v2", ha="center", va="center", fontsize=9)
    ax.text(0.3, 0.73, "triangle 2\nv0, v2, v3", ha="center", va="center", fontsize=9)
    ccw_arrow(ax, (0.7, 0.27), 0.17)
    ccw_arrow(ax, (0.3, 0.73), 0.17)

    offsets = [(-0.04, -0.08), (0.04, -0.08), (0.04, 0.06), (-0.04, 0.06)]
    for (px, py), label, (dx, dy), ha in zip(pts, LABELS, offsets, ["right", "left", "left", "right"]):
        ax.plot(px, py, "o", color=INK, ms=5)
        ax.text(px + dx, py + dy, label, ha=ha, va="center", fontsize=9)

    ax.add_patch(plt.Circle((0.5, 0.5), 0.045, facecolor="white", edgecolor=NORMAL, lw=1.8, zorder=3))
    ax.plot(0.5, 0.5, "o", color=NORMAL, ms=3.5, zorder=4)
    ax.text(0.5, -0.27, "The normal points at you: cross(v1 - v0, v2 - v0) = cross((1, 0, 0), (1, 1, 0)) = (0, 0, 1)",
            ha="center", fontsize=9, color=NORMAL)
    ax.text(0.5, -0.38, "Indices: first+0, first+1, first+2,  first+0, first+2, first+3", ha="center", fontsize=9)
    ax.text(0.5, -0.47, "(first = Vertices.Count before this face's 4 vertices were added)", ha="center", fontsize=8.5, color=MUTED)

    ax.annotate("", (1.62, 0.35), (1.3, 0.35), arrowprops=dict(arrowstyle="-|>", color=MUTED))
    ax.annotate("", (1.3, 0.67), (1.3, 0.35), arrowprops=dict(arrowstyle="-|>", color=MUTED))
    ax.text(1.66, 0.35, "+X", va="center", fontsize=9, color=MUTED)
    ax.text(1.3, 0.71, "+Y", ha="center", fontsize=9, color=MUTED)

    ax.set_xlim(-0.85, 1.85)
    ax.set_ylim(-0.55, 1.3)
    ax.set_aspect("equal")
    ax.set_axis_off()
    ax.set_title("The same face seen from outside (from +Z).\nCorners go counter-clockwise: v0, v1, v2, v3.", fontsize=11, color=INK)


fig = plt.figure(figsize=(12.5, 5.6), dpi=150)
draw_block(fig.add_subplot(1, 2, 1, projection="3d", computed_zorder=False))
draw_face(fig.add_subplot(1, 2, 2))
fig.tight_layout()
OUT.parent.mkdir(parents=True, exist_ok=True)
fig.savefig(OUT, facecolor="white")
print(OUT)
