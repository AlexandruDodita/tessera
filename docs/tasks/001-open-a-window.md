# Task 001: Open a window

**Goal:** a window that opens, gets cleared to a colour of your choice every frame by the GPU (SDL's GPU API on Vulkan, with the validation layer watching), and closes cleanly. No triangles yet: that's Task 002.

It sounds small, and it is the classic "hello world" of graphics. Every later frame of Tessera, chunks and all, goes through exactly the loop you build here.

## Before you start

- Run `scripts/setup.sh` once. It installs the .NET 11 SDK, the Vulkan SDK (shader compiler and validation layers) and the Python tools. `scripts/setup.sh --shell-rc` also puts `dotnet` on your PATH in new shells.
- VS Code offers the recommended extensions when you open the folder (C# Dev Kit, WSL, Slang).

## Where the code goes

| Piece | Where |
|---|---|
| SDL start-up, the window, the event loop, quitting | [`src/Tessera.App/Program.cs`](../../src/Tessera.App/Program.cs) (right now just `return 0;`) |
| Everything GPU: creating the device, claiming the window, the per-frame clear | New file(s) in [`src/Tessera.Render/`](../../src/Tessera.Render/), e.g. a renderer class that App creates with the window and calls once per frame |

Only `Tessera.Render` and `Tessera.App` may touch SDL; both already reference the ppy.SDL3-CS package and allow `unsafe` code. A simple split: App owns the window, Render owns the GPU.

## How to run it

- `scripts/run.sh` (or **F5** in VS Code) builds Debug and runs the app inside WSL. The window shows up on your Windows desktop through WSLg. Vulkan runs on lavapipe, Mesa's CPU driver: slow, but it comes with the validation layer, which is what you want while learning.
- `scripts/win-client.sh` builds a Windows version into `%TEMP%\tessera\win-x64` and runs it on your real GPU. Windows runs have no validation layer, so do your debugging with `run.sh`.
- Anything after the script name goes to the app, e.g. `scripts/run.sh --foo`.

## Steps

These are the blue boxes in the diagram:

1. Start SDL's video system.
2. Create a window (resizable, 1280 x 720 is fine).
3. Create a GPU device: SPIR-V shaders, Vulkan backend, debug mode on in Debug builds.
4. Hand the window to the device, so it gets a swapchain (the window's set of images to draw into).
5. Loop until quit:
   1. Handle events: quit when the window is closed or Esc is pressed.
   2. Draw a frame: get a command buffer, get this frame's window image, run a render pass that clears it, then submit.
6. Shut down in reverse order.

![Frame flow: what runs once at startup, every frame and on quit. Blue is this task, orange is what Task 002 adds](img/001-frame-flow.png)

(Diagram source: [`tools/py/frame_flow.py`](../../tools/py/frame_flow.py).)

## Plumbing you shouldn't have to discover yourself

- **Calling SDL from C#.**
  - Start with `using SDL;` and `using static SDL.SDL3;`, then the functions read like the C docs: `SDL_Init(...)`, `SDL_CreateWindow(...)`.
  - Anything with pointers needs `unsafe`. Top-level statements can't be marked `unsafe`, so wrap the code in an `unsafe { }` block or put it in an `unsafe` class.
  - `SDLBool` converts to and from `bool`, and string parameters take normal C# strings.
- **Forcing Vulkan.** Pass `"vulkan"` as the last argument (the driver name) of `SDL_CreateGPUDevice`. That pins the backend, so every machine runs the same one you debug with validation.
- **Debug mode.** The middle argument of `SDL_CreateGPUDevice` is `debug_mode`. Turn it on with `#if DEBUG`.
  - In debug mode SDL loads the Vulkan validation layer, which `run.sh` and F5 make available.
  - The layer prints problems straight into your terminal as `Validation Error: [ VUID-... ]` blocks. The goal is zero of them.
- **Checking that validation is really on.** Run `SDL_LOGGING=gpu=debug scripts/run.sh`.
  - It should print `Validation layers enabled, expect debug level performance!`.
  - If it says `Validation layers not found` instead, run `scripts/setup.sh`. Without the layer SDL just carries on silently.
  - On lavapipe it also warns `Selected Vulkan device is CPU-based`. That's expected: lavapipe *is* a CPU.
- **lavapipe, WSLg and the layer path** are all set by `run.sh` and F5. Nothing to do in code.
- **Video driver.** SDL uses X11 under WSLg by default. `SDL_VIDEO_DRIVER=wayland scripts/run.sh` works too, if you're curious.

## Hints

Open them only as far as you need. They go from gentle to concrete.

<details>
<summary>1. Which SDL functions?</summary>

The blue boxes in the diagram name one SDL function per step. Read the wiki page for each (links below); every page has the parameters and what the return value means.

The [SDL GPU examples](https://github.com/TheSpydog/SDL_gpu_examples) repo has `ClearScreen.c`, which is this task in C. Reading C and writing C# is a fine way to learn it.
</details>

<details>
<summary>2. How do App and Render talk?</summary>

Keep it boring. For example, App creates the window and passes the `SDL_Window*` to a Render class. That class creates the device in its constructor, has a method that draws one frame, and cleans up in `Dispose`. Events stay in App.
</details>

<details>
<summary>3. The window image is sometimes null</summary>

Use `SDL_WaitAndAcquireGPUSwapchainTexture`. It returns `false` only on a real error. The texture it hands back can still be `null`, for example while the window is minimised. Then skip the render pass, but still submit the command buffer you acquired.
</details>

<details>
<summary>4. How do I clear?</summary>

A render pass with one colour target already clears: begin it, end it, done. The target info (`SDL_GPUColorTargetInfo`) needs:
- `texture`: the window image;
- `load_op = SDL_GPU_LOADOP_CLEAR`;
- `store_op = SDL_GPU_STOREOP_STORE`;
- a `clear_color` (an `SDL_FColor`, each channel 0 to 1).
</details>

<details>
<summary>5. C# structs and pointers</summary>

SDL wants pointers to structs. A local struct lives on the stack, so you can take its address directly:

```csharp
var info = new SDL_GPUColorTargetInfo { /* ... */ };
SDL_GPURenderPass* pass = SDL_BeginGPURenderPass(cmd, &info, 1, null);
```

Events work the same way: `SDL_Event e; while (SDL_PollEvent(&e)) { ... }`. Then check `e.Type`:
- `SDL_EventType.SDL_EVENT_QUIT` means the window was closed.
- For keys, look for `SDL_EVENT_KEY_DOWN` with `e.key.key == SDL_Keycode.SDLK_ESCAPE`.
</details>

<details>
<summary>6. Quitting cleanly</summary>

Reverse order of creation:
1. Wait for the GPU to finish (`SDL_WaitForGPUIdle`).
2. Release the window from the device.
3. Destroy the device.
4. Destroy the window.
5. `SDL_Quit`.
</details>

<details>
<summary>7. It crashed, or nothing shows up</summary>

Almost every SDL function returns `false` or `null` on failure, and `SDL_GetError()` says why. A three-line helper that throws with `SDL_GetError()` when a call fails is worth having from day one. If there's a crash, scroll up: a `Validation Error` just before it is usually the real story.
</details>

## Useful links

- SDL3 wiki: [GPU category overview](https://wiki.libsdl.org/SDL3/CategoryGPU) (read the intro, it explains the whole model), plus:
  - [SDL_Init](https://wiki.libsdl.org/SDL3/SDL_Init)
  - [SDL_CreateWindow](https://wiki.libsdl.org/SDL3/SDL_CreateWindow)
  - [SDL_PollEvent](https://wiki.libsdl.org/SDL3/SDL_PollEvent)
  - [SDL_CreateGPUDevice](https://wiki.libsdl.org/SDL3/SDL_CreateGPUDevice)
  - [SDL_ClaimWindowForGPUDevice](https://wiki.libsdl.org/SDL3/SDL_ClaimWindowForGPUDevice)
  - [SDL_AcquireGPUCommandBuffer](https://wiki.libsdl.org/SDL3/SDL_AcquireGPUCommandBuffer)
  - [SDL_WaitAndAcquireGPUSwapchainTexture](https://wiki.libsdl.org/SDL3/SDL_WaitAndAcquireGPUSwapchainTexture)
  - [SDL_BeginGPURenderPass](https://wiki.libsdl.org/SDL3/SDL_BeginGPURenderPass)
  - [SDL_GPUColorTargetInfo](https://wiki.libsdl.org/SDL3/SDL_GPUColorTargetInfo)
  - [SDL_SubmitGPUCommandBuffer](https://wiki.libsdl.org/SDL3/SDL_SubmitGPUCommandBuffer)
- [SDL GPU examples](https://github.com/TheSpydog/SDL_gpu_examples): `ClearScreen.c` for this task, `WindowResize.c` for later.
- [ppy/SDL3-CS](https://github.com/ppy/SDL3-CS): the C# bindings we use (same names as the C API).

## Done when

- `scripts/run.sh` and F5 open a window that clears to your colour every frame. Esc or the close button quits, and the app exits with code 0.
- The terminal shows no `Validation Error`, and `SDL_LOGGING=gpu=debug` confirms validation was on.
- `scripts/win-client.sh` shows the same window on your Windows GPU.
- `scripts/check.sh` passes.

## After this

[Task 002](002-cube-of-shame.md): put something in that window. Something magenta.
