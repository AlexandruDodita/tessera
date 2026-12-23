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
        SDLBool* keyboard;
        SDL_SetWindowRelativeMouseMode(window, true);

        var lastTicks = SDL_GetTicksNS();
        while (!done)
        {

            float mouseX, mouseY;
            SDL_GetRelativeMouseState(&mouseX, &mouseY);
            
            const float mouseSensitivity = 0.002f; //todo, make this a setting at some point 
            const float maxPitch = MathF.PI / 2f -0.01f; //(when we have a settings menu)

            keyboard = SDL_GetKeyboardState(null);
            var speed = 5.0;
            var now = SDL_GetTicksNS();
            var dtSeconds = (now - lastTicks)/1000000000.0;
            lastTicks = now;
            Vector3 move = Vector3.Zero;
            if (keyboard[(int)SDL_Scancode.SDL_SCANCODE_W])
            {
                move += camera.Forward;
            }
            if (keyboard[(int)SDL_Scancode.SDL_SCANCODE_S])
            {
                move -= camera.Forward;
            }
            if (keyboard[(int)SDL_Scancode.SDL_SCANCODE_A])
            {
                move -= camera.Right;
            }
            if (keyboard[(int)SDL_Scancode.SDL_SCANCODE_D])
            {
                move += camera.Right;
            }

            if (move != Vector3.Zero)
            {
                move = Vector3.Normalize(move) * (float)(speed * dtSeconds);
            }

            camera.Position = new WorldPos(
                camera.Position.x + move.X,
                camera.Position.y + move.Y,
                camera.Position.z + move.Z
            );

            camera.Yaw += mouseX*mouseSensitivity;
            camera.Pitch -= mouseY*mouseSensitivity;
            camera.Pitch = Math.Clamp(camera.Pitch, -maxPitch, maxPitch);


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