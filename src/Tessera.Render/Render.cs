using SDL;
using static SDL.SDL3;
using Tessera.Meshing;
using System.Runtime.InteropServices;
using System.Text;
using System.Numerics;

namespace Tessera.Render;


public unsafe class GpuRenderer : IDisposable
{
    private SDL_Window* _window;
    private SDL_GPUDevice* _device;

    private SDL_GPUBuffer* vtxBuffer;
    private SDL_GPUBuffer* idxBuffer;

    private SDL_GPUGraphicsPipeline* _pipeline;
    private SDL_GPUTexture* _depthTexture;
    private uint _depthWidth;
    private uint _depthHeight;
     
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
        if (vtxBuffer == null)
        {
            throw new InvalidOperationException($"Could not create vertex buffer: {SDL_GetError()}");
        }

        var idxInfo = new SDL_GPUBufferCreateInfo
        {
            usage = SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_INDEX,
            size = (uint)(mesh.Indices.Count * sizeof(uint))
        };
        idxBuffer = SDL_CreateGPUBuffer(_device, &idxInfo);
        if (idxBuffer == null)
        {
            throw new InvalidOperationException($"Could not create index buffer: {SDL_GetError()}");
        }

        var transferInfo =  new SDL_GPUTransferBufferCreateInfo
        {
            usage = SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD,
            size = (uint)(sizeof(ChunkVertex) * mesh.Vertices.Count + (sizeof(uint) * mesh.Indices.Count)),
        };

        var transferBuffer = SDL_CreateGPUTransferBuffer(_device, &transferInfo);
        if (transferBuffer == null)
        {
            throw new InvalidOperationException($"Could not create transfer buffer: {SDL_GetError()}");
        }
        
        var vertexBytes = MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(mesh.Vertices));
        var indexBytes = MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(mesh.Indices));

        var mapped = (byte*)SDL_MapGPUTransferBuffer(_device, transferBuffer, false);
        if (mapped == null)
        {
            throw new InvalidOperationException($"Could not map transfer buffer: {SDL_GetError()}");
        }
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
        if (copyPass == null)
        {
            throw new InvalidOperationException($"Could not begin copy pass: {SDL_GetError()}");
        }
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
        if (!SDL_SubmitGPUCommandBuffer(cmdBuffer))
        {
            throw new InvalidOperationException($"Could not submit upload command buffer: {SDL_GetError()}");
        }
        SDL_ReleaseGPUTransferBuffer(_device, transferBuffer);

        var vertexShader = LoadShader("cube.vert.spv", "vertexMain", SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_VERTEX, 1);
        var fragmentShader = LoadShader("cube.frag.spv", "fragmentMain", SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_FRAGMENT, 0);

        var vtxBufferDesc = new SDL_GPUVertexBufferDescription
        {
            slot = 0,
            input_rate = SDL_GPUVertexInputRate.SDL_GPU_VERTEXINPUTRATE_VERTEX,
            pitch = (uint)sizeof(ChunkVertex)
        };

        var vtxBufferAttr = stackalloc SDL_GPUVertexAttribute[2];
        vtxBufferAttr[0] = new SDL_GPUVertexAttribute
        {
            location = 0,
            buffer_slot = 0,
            format = SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT3,
            offset = 0,
        };
        vtxBufferAttr[1] = new SDL_GPUVertexAttribute
        {
            location = 1,
            buffer_slot = 0,
            format = SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_UBYTE4_NORM,
            offset = 12,
        };

        var vtxBufferInputState = new SDL_GPUVertexInputState
        {
            vertex_buffer_descriptions = &vtxBufferDesc,
            num_vertex_buffers = 1,
            num_vertex_attributes = 2,
            vertex_attributes = vtxBufferAttr
        };

        var colorTarget = new SDL_GPUColorTargetDescription {
            format = SDL_GetGPUSwapchainTextureFormat(_device, _window)
        };

        var pipelineInfo = new SDL_GPUGraphicsPipelineCreateInfo{
            vertex_shader = vertexShader,
            fragment_shader = fragmentShader,
            vertex_input_state = vtxBufferInputState,
            primitive_type = SDL_GPUPrimitiveType.SDL_GPU_PRIMITIVETYPE_TRIANGLELIST,
            target_info =
            {
                num_color_targets = 1,
                color_target_descriptions = &colorTarget,
                has_depth_stencil_target = true,
                depth_stencil_format = SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_D32_FLOAT
            },
            rasterizer_state = new SDL_GPURasterizerState
            {
                cull_mode = SDL_GPUCullMode.SDL_GPU_CULLMODE_BACK,
                front_face = SDL_GPUFrontFace.SDL_GPU_FRONTFACE_COUNTER_CLOCKWISE,
            },
            depth_stencil_state = new SDL_GPUDepthStencilState {
                enable_depth_test = true,
                enable_depth_write = true,
                compare_op = SDL_GPUCompareOp.SDL_GPU_COMPAREOP_LESS
            }
        };

        _pipeline = SDL_CreateGPUGraphicsPipeline(_device, &pipelineInfo);
        var pipelineError = SDL_GetError();

        SDL_ReleaseGPUShader(_device, vertexShader);
        SDL_ReleaseGPUShader(_device, fragmentShader);

        if (_pipeline == null)
        {
            throw new InvalidOperationException($"Could not create pipeline: {pipelineError}");
        }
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
        var camera = new WorldPos(3, 2.5, 3);
        var cubeOrigin =  new WorldPos(0,0,0);

        var offset = new Vector4(
            (float)(cubeOrigin.x-camera.x),
            (float)(cubeOrigin.y-camera.y),
            (float)(cubeOrigin.z-camera.z),
            0
        );

        if (cmdBuffer == null)
        {
            Console.Error.WriteLine("Could not acquire command buffer");
            Console.Error.WriteLine(SDL_GetError());

            return false;
        }



        SDL_GPUTexture* swapchainTexture;

        uint width;
        uint height;

        if (!SDL_WaitAndAcquireGPUSwapchainTexture(cmdBuffer, _window, &swapchainTexture, &width, &height))
        {
            Console.Error.WriteLine("Could not acquire swapchain texture");
            Console.Error.WriteLine(SDL_GetError());

            SDL_CancelGPUCommandBuffer(cmdBuffer);
            return false;
        }

        if (swapchainTexture != null)
        {
            if (_depthTexture == null || width != _depthWidth || height != _depthHeight)
            {
                SDL_ReleaseGPUTexture(_device, _depthTexture);

                var textureInfo = new SDL_GPUTextureCreateInfo{
                    type = SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D,
                    format = SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_D32_FLOAT,
                    usage = SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_DEPTH_STENCIL_TARGET,
                    num_levels = 1,
                    sample_count = SDL_GPUSampleCount.SDL_GPU_SAMPLECOUNT_1,
                    width = width,
                    height = height,
                    layer_count_or_depth = 1
                };
                _depthTexture = SDL_CreateGPUTexture(_device, &textureInfo);
                if (_depthTexture == null)
                {
                    Console.Error.WriteLine("Could not create depth texture");
                    Console.Error.WriteLine(SDL_GetError());

                    SDL_SubmitGPUCommandBuffer(cmdBuffer);
                    return false;
                }

                _depthWidth = width;
                _depthHeight = height;
            }

            var targetInfo = new SDL_GPUColorTargetInfo
            {
                texture = swapchainTexture,

                cycle = true,

                load_op = SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR,

                store_op = SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE,

                clear_color = new SDL_FColor {r = 0.16f, g = 0.47f, b = 0.34f, a =1.0f}
            };

            var depthTargetInfo = new SDL_GPUDepthStencilTargetInfo{
                texture = _depthTexture,
                clear_depth = 1.0f,
                load_op = SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR,
                store_op = SDL_GPUStoreOp.SDL_GPU_STOREOP_DONT_CARE,
                stencil_load_op = SDL_GPULoadOp.SDL_GPU_LOADOP_DONT_CARE,
                stencil_store_op = SDL_GPUStoreOp.SDL_GPU_STOREOP_DONT_CARE
            };
            var renderPass = SDL_BeginGPURenderPass(cmdBuffer, &targetInfo, 1, &depthTargetInfo);
            if (renderPass == null)
            {
                Console.Error.WriteLine("Could not begin render pass");
                Console.Error.WriteLine(SDL_GetError());

                SDL_SubmitGPUCommandBuffer(cmdBuffer);
                return false;
            }
            else
            {
                SDL_BindGPUGraphicsPipeline(renderPass, _pipeline);
                var vtxBinding = new SDL_GPUBufferBinding
                {
                    buffer = vtxBuffer,
                    offset = 0
                };
                SDL_BindGPUVertexBuffers(renderPass, 0, &vtxBinding, 1);

                var idxBinding = new SDL_GPUBufferBinding
                {
                    buffer = idxBuffer,
                    offset = 0
                };

                SDL_BindGPUIndexBuffer(renderPass, &idxBinding, SDL_GPUIndexElementSize.SDL_GPU_INDEXELEMENTSIZE_32BIT);

                var view = Matrix4x4.CreateLookAt(new Vector3(0f), new Vector3(-2.5f, -2f, -2.5f), new Vector3(0f,1f,0f));
                var projection = Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI / 3, (float)width/height, 0.1f, 100f);
                var mvp = view*projection;

                var cameraUniforms = new CameraUniforms{mvp=mvp, offset=offset};

                SDL_PushGPUVertexUniformData(cmdBuffer, 0, (nint)(&cameraUniforms), (uint)sizeof(CameraUniforms));

                SDL_DrawGPUIndexedPrimitives(renderPass, 36, 1, 0, 0, 0);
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
        SDL_ReleaseGPUGraphicsPipeline(_device, _pipeline);
        SDL_ReleaseGPUTexture(_device, _depthTexture);
        SDL_ReleaseWindowFromGPUDevice(_device, _window);
        SDL_DestroyGPUDevice(_device);
    }
}