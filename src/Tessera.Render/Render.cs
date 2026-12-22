using SDL;
using static SDL.SDL3;
using Tessera.Meshing;
using System.Runtime.InteropServices;
using System.Text;

namespace Tessera.Render;


public unsafe class GpuRenderer : IDisposable
{
    private SDL_Window* _window;
    private SDL_GPUDevice* _device;

    private SDL_GPUBuffer* vtxBuffer;
    private SDL_GPUBuffer* idxBuffer;
    private uint _shaderFormat = SDL_GPU_SHADERFORMAT_SPIRV;

#if DEBUG
    private const bool DebugMode = true;
#else
    private const bool DebugMode = false;
#endif


    public GpuRenderer(SDL_Window* window)
    {
        _window = window;
        _device = SDL_CreateGPUDevice((SDL_GPUShaderFormat) _shaderFormat, DebugMode, "vulkan");

        if (_device == null)
        {
            throw new InvalidOperationException($"Could not initialize Gpu Device: {SDL_GetError()}");
        }
        if (!SDL_ClaimWindowForGPUDevice(_device, _window))
        {
            var error = SDL_GetError();
            SDL_DestroyGPUDevice(_device);

            throw new InvalidOperationException($"Could not claim window for Gpu Device: {error}");
        }

        var mesh = CubeMesh.Create();
        var vtxInfo = new SDL_GPUBufferCreateInfo{
            usage = SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_VERTEX,
            size = (uint)(mesh.Vertices.Count * sizeof(ChunkVertex)),
        };
        vtxBuffer = SDL_CreateGPUBuffer(_device, &vtxInfo);

        var idxInfo = new SDL_GPUBufferCreateInfo
        {
            usage = SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_INDEX,
            size = (uint)(mesh.Indices.Count * sizeof(uint))
        };
        idxBuffer = SDL_CreateGPUBuffer(_device, &idxInfo);

        var transferInfo =  new SDL_GPUTransferBufferCreateInfo
        {
            usage = SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD,
            size = (uint)(sizeof(ChunkVertex) * mesh.Vertices.Count + (sizeof(uint) * mesh.Indices.Count)),
        };

        var transferBuffer = SDL_CreateGPUTransferBuffer(_device, &transferInfo);
        
        var vertexBytes = MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(mesh.Vertices));
        var indexBytes = MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(mesh.Indices));

        var mapped = (byte*)SDL_MapGPUTransferBuffer(_device, transferBuffer, false);
        var target = new Span<byte>(mapped, vertexBytes.Length + indexBytes.Length);

        vertexBytes.CopyTo(target);
        indexBytes.CopyTo(target[vertexBytes.Length..]);

        SDL_UnmapGPUTransferBuffer(_device, transferBuffer);
        
        var cmdBuffer = SDL_AcquireGPUCommandBuffer(_device);
        if (cmdBuffer == null)
        {
            var error = SDL_GetError();
            throw new InvalidOperationException($"Could not acquire command buffer: {error}");
        }
        var copyPass = SDL_BeginGPUCopyPass(cmdBuffer);
        var transferBufferLoc = new SDL_GPUTransferBufferLocation{
            transfer_buffer = transferBuffer,
            offset = 0
        };

        var destination = new SDL_GPUBufferRegion
        {
            buffer = vtxBuffer,
            offset = 0,
            size = (uint)(sizeof(ChunkVertex) * mesh.Vertices.Count),
        };
        SDL_UploadToGPUBuffer(copyPass, &transferBufferLoc, &destination, false);

        var transferBufferIdxLoc = new SDL_GPUTransferBufferLocation
        {
            transfer_buffer = transferBuffer,
            offset = (uint)vertexBytes.Length,
        };

        var destinationIdx = new SDL_GPUBufferRegion
        {
            buffer = idxBuffer,
            offset = 0,
            size = (uint)(sizeof(uint) * mesh.Indices.Count)
        };

        SDL_UploadToGPUBuffer(copyPass, &transferBufferIdxLoc, &destinationIdx, false);

        SDL_EndGPUCopyPass(copyPass);
        SDL_SubmitGPUCommandBuffer(cmdBuffer);
        SDL_ReleaseGPUTransferBuffer(_device, transferBuffer);

        var vertexShader = LoadShader("cube.vert.spv", "vertexMain", SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_VERTEX, 1);
        var fragmentShader = LoadShader("cube.frag.spv", "fragmentMain", SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_FRAGMENT, 0);
    }

    private SDL_GPUShader* LoadShader(string fileName, string entrypoint, SDL_GPUShaderStage stage, uint numUniformBuffers)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "shaders", fileName));

        // SDL expects a null-terminated name.
        var entrypointBytes = Encoding.UTF8.GetBytes(entrypoint + '\0');

        fixed (byte* code = bytes)
        fixed (byte* entry = entrypointBytes)
        {
            var info = new SDL_GPUShaderCreateInfo
            {
                code = code,
                code_size = (nuint)bytes.Length,
                entrypoint = entry,
                format = (SDL_GPUShaderFormat)_shaderFormat,
                stage = stage,
                num_uniform_buffers = numUniformBuffers,
            };

            var shader = SDL_CreateGPUShader(_device, &info);
            if (shader == null)
            {
                throw new InvalidOperationException($"Could not create shader {fileName}: {SDL_GetError()}");
            }

            return shader;
        }
    }

    // False when the frame failed; the error is already logged.
    public unsafe bool DrawFrame()
    {
        var cmdBuffer = SDL_AcquireGPUCommandBuffer(_device);
        if (cmdBuffer == null)
        {
            Console.Error.WriteLine("Could not acquire command buffer");
            Console.Error.WriteLine(SDL_GetError());

            return false;
        }



        SDL_GPUTexture* swapchainTexture;

        if (!SDL_WaitAndAcquireGPUSwapchainTexture(cmdBuffer, _window, &swapchainTexture, null, null))
        {
            Console.Error.WriteLine("Could not acquire swapchain texture");
            Console.Error.WriteLine(SDL_GetError());

            SDL_CancelGPUCommandBuffer(cmdBuffer);
            return false;
        }


        var targetInfo = new SDL_GPUColorTargetInfo
        {
            texture = swapchainTexture,

            cycle = true,

            load_op = SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR,

            store_op = SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE,

            clear_color = new SDL_FColor {r = 0.16f, g = 0.47f, b = 0.34f, a =1.0f}
        };

        
        // Null while the window is minimised: skip the pass, still submit.
        if (swapchainTexture != null)
        {
            var renderPass = SDL_BeginGPURenderPass(cmdBuffer, &targetInfo, 1, null);
            if (renderPass == null)
            {
                Console.Error.WriteLine("Could not begin render pass");
                Console.Error.WriteLine(SDL_GetError());

                SDL_SubmitGPUCommandBuffer(cmdBuffer);
                return false;
            }
            else
            {
                SDL_EndGPURenderPass(renderPass);
            }
        }

        if (!SDL_SubmitGPUCommandBuffer(cmdBuffer))
        {
            Console.Error.WriteLine("Could not submit command buffer");
            Console.Error.WriteLine(SDL_GetError());

            return false;
        }

        return true;
    }

    public void Dispose()
    {
        //free gpu stuff here
        SDL_ReleaseGPUBuffer(_device, vtxBuffer);
        SDL_ReleaseGPUBuffer(_device, idxBuffer);

        if (!SDL_WaitForGPUIdle(_device))
        {
            Console.Error.WriteLine("Could not wait for GPU idle");
            Console.Error.WriteLine(SDL_GetError());
        }
        SDL_ReleaseWindowFromGPUDevice(_device, _window);
        SDL_DestroyGPUDevice(_device);
    }
}