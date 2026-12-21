"""Tasks 001 and 002 diagram: what happens once, every frame and on quit, and which task adds each step.

Run: uv run --project tools/py python tools/py/frame_flow.py  (writes docs/tasks/img/001-frame-flow.png)
"""

from pathlib import Path

import matplotlib

matplotlib.use("Agg")
import matplotlib.pyplot as plt
from matplotlib.patches import FancyArrowPatch, FancyBboxPatch, Patch

OUT = Path(__file__).resolve().parents[2] / "docs/tasks/img/001-frame-flow.png"
INK, MUTED = "#222222", "#555555"
T001, T002 = "#cfe3f7", "#f3c08c"

# (task, what it does, SDL call)
COLUMNS = {
    "Once, at startup": [
        (1, "Start SDL's video system", "SDL_Init"),
        (1, "Open a window", "SDL_CreateWindow"),
        (1, "Create the GPU device (Vulkan, debug)", "SDL_CreateGPUDevice"),
        (1, "Hand the window to the device", "SDL_ClaimWindowForGPUDevice"),
        (2, "Load the two shaders", "SDL_CreateGPUShader"),
        (2, "Build the pipeline", "SDL_CreateGPUGraphicsPipeline"),
        (2, "Upload the cube (copy pass)", "SDL_CreateGPUTransferBuffer, SDL_UploadToGPUBuffer"),
        (2, "Create the depth texture", "SDL_CreateGPUTexture"),
    ],
    "Every frame": [
        (1, "Handle events (quit? Esc?)", "SDL_PollEvent"),
        (1, "Get a command buffer", "SDL_AcquireGPUCommandBuffer"),
        (1, "Get this frame's window image", "SDL_WaitAndAcquireGPUSwapchainTexture"),
        (1, "Begin render pass: clear colour (+ depth)", "SDL_BeginGPURenderPass"),
        (2, "Bind pipeline, vertex + index buffers", "SDL_BindGPUGraphicsPipeline, ...Buffers"),
        (2, "Push the camera uniforms", "SDL_PushGPUVertexUniformData"),
        (2, "Draw the cube", "SDL_DrawGPUIndexedPrimitives"),
        (1, "End the render pass", "SDL_EndGPURenderPass"),
        (1, "Submit: the GPU starts working", "SDL_SubmitGPUCommandBuffer"),
    ],
    "On quit": [
        (1, "Wait until the GPU is done", "SDL_WaitForGPUIdle"),
        (2, "Release buffers, textures, pipeline", "SDL_ReleaseGPU..."),
        (1, "Take the window back, destroy device", "SDL_ReleaseWindowFromGPUDevice, SDL_DestroyGPUDevice"),
        (1, "Close the window, stop SDL", "SDL_DestroyWindow, SDL_Quit"),
    ],
}

BOX_W, BOX_H, GAP, COL_GAP = 4.9, 0.78, 0.32, 1.1

fig, ax = plt.subplots(figsize=(14, 10), dpi=150)
for col, (title, steps) in enumerate(COLUMNS.items()):
    x = col * (BOX_W + COL_GAP)
    ax.text(x + BOX_W / 2, 0.75, title, ha="center", fontsize=13, weight="bold", color=INK)
    tops = []
    for row, (task, what, call) in enumerate(steps):
        y = -row * (BOX_H + GAP)
        tops.append(y)
        ax.add_patch(FancyBboxPatch((x, y - BOX_H), BOX_W, BOX_H, boxstyle="round,pad=0.02,rounding_size=0.12",
                                    facecolor=T001 if task == 1 else T002, edgecolor=INK, lw=1.1))
        ax.text(x + 0.15, y - 0.28, what, fontsize=10.5, color=INK, va="center")
        ax.text(x + 0.15, y - 0.58, call, fontsize=8, color=MUTED, va="center", family="monospace")
        if row:
            ax.annotate("", (x + BOX_W / 2, y), (x + BOX_W / 2, y + GAP),
                        arrowprops=dict(arrowstyle="-|>", color=INK, lw=1.1))
    if title == "Every frame":
        right, bottom, top = x + BOX_W, tops[-1] - BOX_H / 2, tops[0] - BOX_H / 2
        ax.plot([right, right + 0.35, right + 0.35], [bottom, bottom, top], color=MUTED, lw=1.4, ls="--")
        ax.annotate("", (right, top), (right + 0.35, top), arrowprops=dict(arrowstyle="-|>", color=MUTED, lw=1.4))
        ax.text(right + 0.5, (bottom + top) / 2, "until\nquit", fontsize=10, color=MUTED, va="center")

ax.legend(handles=[Patch(facecolor=T001, edgecolor=INK, label="Task 001: open a window"),
                   Patch(facecolor=T002, edgecolor=INK, label="Task 002 adds: the cube of shame")],
          loc="lower right", fontsize=10.5, frameon=False)
ax.set_xlim(-0.2, 3 * BOX_W + 2 * COL_GAP + 0.2)
ax.set_ylim(-9 * (BOX_H + GAP) - 0.2, 1.1)
ax.set_aspect("equal")
ax.set_axis_off()
fig.tight_layout()
OUT.parent.mkdir(parents=True, exist_ok=True)
fig.savefig(OUT, facecolor="white", bbox_inches="tight")
print(OUT)
