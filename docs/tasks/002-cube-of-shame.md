# Task 002: The cube of shame

**Goal:** draw a magenta cube in your Task 001 window. You write your own shaders, upload the cube to the GPU, add a camera, a depth buffer and back-face culling. It's one block's worth of faces, and it's called the cube of shame because it's a placeholder.

The cube uses the same vertex type and the same rules as the chunk mesher. So in [Task 003](003-chunk-mesher.md) the mesher's output simply replaces the cube's vertices, and the rest of the renderer you build here stays as it is.

## What you're given

| Piece | Where | What it does |
|---|---|---|
| `ChunkVertex` | [`src/Tessera.Meshing/ChunkVertex.cs`](../../src/Tessera.Meshing/ChunkVertex.cs) | One vertex, 16 bytes: `Vector3 Position`, then `uint Color` (bytes R, G, B, A). |
| `ChunkMesh` | [`src/Tessera.Meshing/ChunkMesh.cs`](../../src/Tessera.Meshing/ChunkMesh.cs) | A `Vertices` list and an `Indices` list (`uint`). Build the cube as one of these. |
| Magenta | `0xFFFF00FF` | As a `ChunkVertex.Color`: R = 255, G = 0, B = 255, A = 255. |
| Shader build step | [`src/Tessera.App/Shaders.targets`](../../src/Tessera.App/Shaders.targets) | Compiles `shaders/*.slang` to SPIR-V on every build (details below). |

## Where the code goes

- `shaders/cube.slang`: the vertex and fragment shader, in one file.
- `src/Tessera.Render/`: the GPU code from Task 001 (moved there first, see below), then loading shaders, the pipeline, buffers and upload, the depth texture, drawing.
- The cube's mesh (24 vertices, 36 indices): anywhere in Render or App. It's throwaway.
- The camera: positions in `double`, in App or a small type in Render.

## First: move the GPU code into Tessera.Render

Your Task 001 code lives in `Program.cs`. This task adds a pipeline, buffers and a depth texture, so split it before the cube moves in:
- **App** (`Program.cs`) keeps SDL start-up, the window, the event loop and quitting.
- **Render** (new file(s) in [`src/Tessera.Render/`](../../src/Tessera.Render/)) takes the GPU half: creating the device, claiming the window, the per-frame clear, and releasing it all on quit.

Keep it boring. For example, App creates the window and passes the `SDL_Window*` to a renderer class. That class creates the device in its constructor, has a method that draws one frame, and cleans up in `Dispose`. Events stay in App.

Only `Tessera.Render` and `Tessera.App` may touch SDL. `Tessera.Render` already references the ppy.SDL3-CS package and allows `unsafe` code.

Before the cube: `scripts/run.sh` looks and behaves exactly as at the end of Task 001, and `Program.cs` has no GPU calls left.

## Steps

These are the orange boxes in the [frame flow diagram](img/001-frame-flow.png):

1. **Shaders.**
   - The vertex shader takes a position and a colour and outputs a clip-space position.
   - The fragment shader outputs a colour, shaded a bit so the faces don't all look the same.
2. **Pipeline.** One object that bundles the shaders with:
   - the vertex layout;
   - triangle lists;
   - back-face culling;
   - depth testing;
   - the colour and depth formats.
3. **The cube.** Fill a `ChunkMesh` following the rules below.
4. **Upload.** Create a vertex buffer and an index buffer on the GPU. Fill them through a transfer buffer and a copy pass.
5. **Depth texture.** Make it the same size as the window image, and recreate it when the window size changes.
6. **Camera.** A fixed position or a simple orbit; the fly camera comes last, in its own part below. It produces a view matrix, a projection matrix and the cube's offset from the camera.
7. **Per frame.**
   1. Begin the render pass with a colour target and a depth target.
   2. Bind the pipeline and both buffers.
   3. Push the camera uniforms.
   4. Draw 36 indices.
8. **Quit.** Release everything you created.

## The rules

1. **Coordinates.** Right-handed, +Y up. The cube is block (0, 0, 0), which fills the box from (0, 0, 0) to (1, 1, 1).
2. **Faces.**
   - Each of the 6 faces gets its own 4 vertices and 6 indices (two triangles).
   - Corners go counter-clockwise when you look at the face from outside the block: `cross(v1 - v0, v2 - v0)` points out.
   - The diagram is the same one Task 003 uses, so this is the mesher's rule too:

   ![The +Z face of a block: corners v0 to v3 counter-clockwise seen from outside, split into two triangles along the v0-v2 diagonal](img/003-face-winding.png)
3. **Pipeline state.** Cull back faces, with counter-clockwise as the front face. Depth test and depth write on, compare `LESS`.
4. **Camera-relative rendering.**
   - World positions stay in `double` on the CPU.
   - The view matrix only rotates.
   - Each draw gets an offset: object origin minus camera position, subtracted in `double` and then cast to `float`. The shader adds it to every vertex.
   - It looks like overkill for one cube at the origin. It's the habit that keeps a world of millions of blocks from shaking ([research/07](../research/07-precision-determinism-budgets.md)).

   ![Camera-relative rendering: big world coordinates stay on the CPU in double; the GPU only gets small offsets from the camera](img/002-camera-relative.png)

   (Diagram source: [`tools/py/camera_relative.py`](../../tools/py/camera_relative.py).)
5. **Vertex layout = `ChunkVertex`.**
   - Stride 16.
   - Position at offset 0 as `SDL_GPU_VERTEXELEMENTFORMAT_FLOAT3` (location 0).
   - Colour at offset 12 as `SDL_GPU_VERTEXELEMENTFORMAT_UBYTE4_NORM` (location 1). It reaches the shader as a `float4` from 0 to 1.
   - Indices are 32-bit.

## Plumbing you shouldn't have to discover yourself

- **Shader files.**
  - Put the shaders in `shaders/cube.slang`. Every build compiles it, through the build step in `Shaders.targets`.
  - A function named `vertexMain` becomes `cube.vert.spv`, and one named `fragmentMain` becomes `cube.frag.spv`. Files with neither are treated as modules for other shaders to `import`.
  - The output lands in `shaders/` next to the app: load it from `Path.Combine(AppContext.BaseDirectory, "shaders", "cube.vert.spv")`.
  - Inside the SPIR-V the entry points keep their names. So the entry point you give SDL is `vertexMain` or `fragmentMain`, as a null-terminated UTF-8 string, e.g. `"vertexMain\0"u8` inside a `fixed`.
  - Shader compile errors show up as build errors pointing at the `.slang` file.
- **Where SDL expects uniforms.**
  - SDL GPU reads uniform buffers from fixed descriptor sets: **set 1 for vertex shaders, set 3 for fragment shaders**. The binding number is the slot you pass to `SDL_PushGPUVertexUniformData`.
  - In Slang that's `[[vk::binding(0, 1)]] ConstantBuffer<YourStruct> camera;`. The HLSL-style `register(b0, space1)` is rejected by the build (warnings are errors).
  - Also tell SDL how many uniform buffers each shader uses: `num_uniform_buffers` in `SDL_GPUShaderCreateInfo` (1 for the vertex shader, 0 for the fragment shader).
  - Get either one wrong and you get a `Validation Error` (`VUID-VkGraphicsPipelineCreateInfo-layout-07988`), and on lavapipe a crash right after it.
- **SPIR-V version.** The build step emits SPIR-V 1.0, the version SDL's Vulkan device accepts by default. Nothing to do; just don't be surprised by it.

## Hints

Open them only as far as you need. They go from gentle to concrete.

<details>
<summary>1. Where do I start?</summary>

Get *something* on screen first, then make it right:
1. The cube with a fixed camera and no depth buffer. A single cube with back-face culling looks right even without depth.
2. Then the depth texture.
3. Then the orbiting camera.

The SDL GPU examples `BasicVertexBuffer.c` and `CullMode.c` cover the pipeline and upload parts in C.
</details>

<details>
<summary>2. What goes in the shader?</summary>

- A struct for the vertex inputs: a `float3` position and a `float4` colour, in the same order as the vertex attributes.
- A struct for the vertex outputs: one field marked `SV_Position` (the clip-space position) plus whatever the fragment shader needs, at least the colour.
- A `ConstantBuffer` for the camera.
- The vertex function computes the clip position. The fragment function returns a `float4` marked `SV_Target`.

The [Slang user guide](https://shader-slang.org/slang/user-guide/) covers the syntax; it's close to HLSL.
</details>

<details>
<summary>3. The transfer-buffer dance</summary>

The GPU can't read your C# lists directly. You copy through a staging area:
1. Create the GPU buffers: one with `SDL_GPU_BUFFERUSAGE_VERTEX`, one with `SDL_GPU_BUFFERUSAGE_INDEX`.
2. Create one transfer buffer (`SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD`) big enough for both. Map it, copy the bytes in, unmap.
   - `CollectionsMarshal.AsSpan(list)` gives a span over a list's memory.
   - `MemoryMarshal.AsBytes(span)` views it as bytes.
3. Acquire a command buffer, begin a copy pass, call `SDL_UploadToGPUBuffer` once per buffer, end the pass, submit.
4. Release the transfer buffer. SDL waits until the GPU has finished with it, so you can do this straight after the submit.
</details>

<details>
<summary>4. Matrices: the order matters, and the mistakes are silent</summary>

`System.Numerics` uses row vectors (`v * M`): the transform applied first goes on the left.
- In C#: `viewProj = view * projection`.
- In Slang: `mul(camera.viewProj, float4(position, 1))`.
- Push the `Matrix4x4` as it is, with no transpose.

Swap either order and the screen stays empty, *without* a validation error. That's the most confusing bug in this task, so check it first when you see nothing.

`Matrix4x4.CreatePerspectiveFieldOfView` (right-handed, depth 0 to 1) already matches SDL. The image comes out the right way up with no flipping.
</details>

<details>
<summary>5. The camera, camera-relative</summary>

- View: `Matrix4x4.CreateLookAt(Vector3.Zero, forward, Vector3.UnitY)`. The eye is at the origin, so it only rotates. For an orbit, `forward` points from the camera to the cube's centre.
- Per draw: `offset = (float)(cubeOrigin - cameraPosition)`, computed per axis in `double`.
- Uniform struct: a `Matrix4x4` plus a `Vector4` for the offset. On the Slang side that's `float4x4` and `float4`. Using `float4` instead of `float3` sidesteps padding rules between C# and the GPU.
</details>

<details>
<summary>6. The depth buffer</summary>

- **Texture.** `SDL_CreateGPUTexture` with:
  - format `SDL_GPU_TEXTUREFORMAT_D32_FLOAT`;
  - usage `SDL_GPU_TEXTUREUSAGE_DEPTH_STENCIL_TARGET`;
  - the window image's width and height.
- **Render pass.** Pass an `SDL_GPUDepthStencilTargetInfo` with:
  - `clear_depth = 1`;
  - `load_op` CLEAR, `store_op` DONT_CARE;
  - stencil load and store DONT_CARE.
- **Pipeline.** `has_depth_stencil_target = true` and the same format.
- **Resizing.** When the window image's size changes, release the depth texture and make a new one.
</details>

<details>
<summary>7. All faces look the same</summary>

Flat colour means flat cube. A cheap trick needs no normals in the vertex data:
1. Pass the camera-relative position from the vertex shader to the fragment shader.
2. Compute `normalize(cross(ddy(p), ddx(p)))`: the face's normal, from how the position changes between neighbouring pixels.
3. Light it with something like `0.35 + 0.65 * saturate(dot(n, normalize(float3(0.4, 1, 0.7))))`.

Mind the order: `ddy` first. The framebuffer's y axis points down, so `cross(ddx, ddy)` gives the *inward* normal and every visible face goes dark.
</details>

<details>
<summary>8. What am I looking at? (symptom table)</summary>

| You see | Most likely |
|---|---|
| Nothing, no validation errors | Matrix order (hint 4), or the camera is inside or behind the cube |
| An open box: far walls and floor visible, near faces missing | Winding or front face: the pipeline must say counter-clockwise, and the cube's corners must be counter-clockwise from outside |
| Every face equally dark | Normal sign in the shading trick (hint 7) |
| Things behind the cube drawn on top of it | Depth test off, or no depth target in the render pass |
| A `Validation Error` and then a crash | Uniform buffer in the wrong set, or a wrong `num_uniform_buffers` (see Plumbing) |
</details>

## Last part: fly camera

The cube works without it, but you need it to look around a whole chunk in Task 003.

- Use WASD to move and the mouse to look.
- `SDL_SetWindowRelativeMouseMode` hides and captures the mouse, and `SDL_EVENT_MOUSE_MOTION` gives `xrel` and `yrel`.
- `SDL_GetKeyboardState` tells you which keys are held.
- Scale the movement by the frame time (`SDL_GetTicksNS`).
- Keep yaw and pitch as floats, and the position in `double`.

## Useful links

- SDL3 wiki:
  - [SDL_CreateGPUShader](https://wiki.libsdl.org/SDL3/SDL_CreateGPUShader) (the descriptor-set rules are under "Remarks")
  - [SDL_CreateGPUGraphicsPipeline](https://wiki.libsdl.org/SDL3/SDL_CreateGPUGraphicsPipeline)
  - [SDL_GPUGraphicsPipelineCreateInfo](https://wiki.libsdl.org/SDL3/SDL_GPUGraphicsPipelineCreateInfo)
  - [SDL_CreateGPUBuffer](https://wiki.libsdl.org/SDL3/SDL_CreateGPUBuffer)
  - [SDL_CreateGPUTransferBuffer](https://wiki.libsdl.org/SDL3/SDL_CreateGPUTransferBuffer)
  - [SDL_UploadToGPUBuffer](https://wiki.libsdl.org/SDL3/SDL_UploadToGPUBuffer)
  - [SDL_CreateGPUTexture](https://wiki.libsdl.org/SDL3/SDL_CreateGPUTexture)
  - [SDL_PushGPUVertexUniformData](https://wiki.libsdl.org/SDL3/SDL_PushGPUVertexUniformData)
  - [SDL_DrawGPUIndexedPrimitives](https://wiki.libsdl.org/SDL3/SDL_DrawGPUIndexedPrimitives)
- [SDL GPU examples](https://github.com/TheSpydog/SDL_gpu_examples): `BasicVertexBuffer.c`, `CullMode.c`, `WindowResize.c`.
- [Slang user guide](https://shader-slang.org/slang/user-guide/).
- System.Numerics: [CreatePerspectiveFieldOfView](https://learn.microsoft.com/en-us/dotnet/api/system.numerics.matrix4x4.createperspectivefieldofview), [CreateLookAt](https://learn.microsoft.com/en-us/dotnet/api/system.numerics.matrix4x4.createlookat).

## Done when

- `scripts/run.sh` shows the magenta cube:
  - right way up;
  - faces in visibly different shades;
  - not inside out.
- Resizing the window keeps it working, and the terminal shows no `Validation Error`.
- `Program.cs` keeps the window and events; all GPU code lives in `Tessera.Render`.
- `scripts/win-client.sh` shows the same on your Windows GPU.
- `scripts/check.sh` passes.
- Fly camera: WASD moves, the mouse looks, and the speed doesn't depend on the frame rate.

## After this

[Task 003](003-chunk-mesher.md): the mesher turns a whole chunk into triangles, and the cube of shame retires.
