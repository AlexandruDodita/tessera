// Start here: docs/tasks/002-cube-of-shame.md
using SDL;
using static SDL.SDL3;
namespace Tessera.App;

class App {
    unsafe static int Main(string[] args){
        if (!SDL_Init(SDL.SDL_InitFlags.SDL_INIT_VIDEO))
        {
            Console.Error.WriteLine("Could not initialize SDL");
            Console.Error.WriteLine(SDL_GetError());

            return 1;
        }
        var done = false;
        var exitCode = 0;
        var window = SDL_CreateWindow("Tessera Test", 1280, 720, SDL_WindowFlags.SDL_WINDOW_RESIZABLE);

        if (window == null)
        {
            Console.Error.WriteLine("Could not create window");
            Console.Error.WriteLine(SDL_GetError());

            return 1;
        }

        var shaderFormat = SDL_GPU_SHADERFORMAT_SPIRV;
#if DEBUG
        var debugMode = true;
#else
        var debugMode = false;
#endif
        var gpuDevice = SDL_CreateGPUDevice((SDL_GPUShaderFormat) shaderFormat, debugMode, "vulkan");

        if (gpuDevice == null)
        {
            Console.Error.WriteLine("Could not initialize Gpu Device");
            Console.Error.WriteLine(SDL_GetError());

            return 1;
        }

        if (!SDL_ClaimWindowForGPUDevice(gpuDevice, window))
        {
            Console.Error.WriteLine("Could not claim window for Gpu Device");
            Console.Error.WriteLine(SDL_GetError());

            return 1;
        }
        // SDL_CreateGPUShader(gpuDevice, )

      

        //draw loop
        SDL_Event sdlevent;
        while (!done)
        {
            var cmdBuffer = SDL_AcquireGPUCommandBuffer(gpuDevice);
            if (cmdBuffer == null)
            {
                Console.Error.WriteLine("Could not acquire command buffer");
                Console.Error.WriteLine(SDL_GetError());

                exitCode = 1;
                break;
            }
            SDL_GPUTexture* swapchainTexture;

            if (!SDL_WaitAndAcquireGPUSwapchainTexture(cmdBuffer, window, &swapchainTexture, null, null))
            {
                Console.Error.WriteLine("Could not acquire swapchain texture");
                Console.Error.WriteLine(SDL_GetError());

                SDL_CancelGPUCommandBuffer(cmdBuffer);
                exitCode = 1;
                break;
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

                    exitCode = 1;
                    done = true;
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

                exitCode = 1;
                break;
            }

            while (SDL_PollEvent(&sdlevent))
            {
                if ((SDL_EventType)sdlevent.type == SDL_EventType.SDL_EVENT_QUIT ||
                    ((SDL_EventType)sdlevent.type == SDL_EventType.SDL_EVENT_KEY_DOWN && sdlevent.key.key == SDL_Keycode.SDLK_ESCAPE))
                {
                    done = true;

                }
            }
        }

        if (!SDL_WaitForGPUIdle(gpuDevice))
        {
            Console.Error.WriteLine("Could not wait for GPU idle");
            Console.Error.WriteLine(SDL_GetError());

            exitCode = 1;
        }
        SDL_ReleaseWindowFromGPUDevice(gpuDevice, window);
        SDL_DestroyGPUDevice(gpuDevice);
        SDL_DestroyWindow(window);
        SDL_Quit();

        return exitCode;
    }
}