// Start here: docs/tasks/002-cube-of-shame.md
using SDL;
using static SDL.SDL3;
using Tessera.Common;
using Tessera.Render;
using System.Numerics;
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

        var renderer = new GpuRenderer(window);

        var lookDirection = new Vector3(-2.5f, -2f, -2.5f);
        var camera = new Camera(
            new WorldPos(3, 2.5, 3),
            yaw: MathF.Atan2(lookDirection.X, -lookDirection.Z),
            pitch: MathF.Asin(lookDirection.Y / lookDirection.Length()));

        // SDL_CreateGPUShader(gpuDevice, )

      

        //draw loop
        SDL_Event sdlevent;
        while (!done)
        {
            if (!renderer.DrawFrame(camera))
            {
                exitCode = 1;
                done = true;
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

        renderer.Dispose();
        SDL_DestroyWindow(window);
        SDL_Quit();

        return exitCode;
    }
}