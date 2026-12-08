using System;
using SDL3;

namespace IsaClient.Fna;

public static class FnaGl
{
	public static void Create(bool mac, out IntPtr window, out IntPtr context)
	{
		if (!SDL.SDL_InitSubSystem(SDL.SDL_InitFlags.SDL_INIT_VIDEO))
		{
			throw new InvalidOperationException("No video for OpenGL: " + SDL.SDL_GetError());
		}
		SDL.SDL_GL_SetAttribute(SDL.SDL_GLAttr.SDL_GL_CONTEXT_PROFILE_MASK, 1);
		SDL.SDL_GL_SetAttribute(SDL.SDL_GLAttr.SDL_GL_CONTEXT_MAJOR_VERSION, 3);
		SDL.SDL_GL_SetAttribute(SDL.SDL_GLAttr.SDL_GL_CONTEXT_MINOR_VERSION, mac ? 2 : 3);
		if (mac)
		{
			SDL.SDL_GL_SetAttribute(SDL.SDL_GLAttr.SDL_GL_CONTEXT_FLAGS, 2);
		}
		SDL.SDL_GL_SetAttribute(SDL.SDL_GLAttr.SDL_GL_DEPTH_SIZE, 24);
		SDL.SDL_GL_SetAttribute(SDL.SDL_GLAttr.SDL_GL_STENCIL_SIZE, 8);
		window = SDL.SDL_CreateWindow("IsaClient console", 16, 16, SDL.SDL_WindowFlags.SDL_WINDOW_OPENGL | SDL.SDL_WindowFlags.SDL_WINDOW_HIDDEN);
		if (window == IntPtr.Zero)
		{
			throw new InvalidOperationException("No hidden window: " + SDL.SDL_GetError());
		}
		context = SDL.SDL_GL_CreateContext(window);
		if (context == IntPtr.Zero)
		{
			throw new InvalidOperationException("No OpenGL context: " + SDL.SDL_GetError());
		}
	}

	public static void Destroy(IntPtr window, IntPtr context)
	{
		SDL.SDL_GL_MakeCurrent(window, IntPtr.Zero);
		SDL.SDL_GL_DestroyContext(context);
	}

	public static bool MakeCurrent(IntPtr window, IntPtr context)
	{
		return SDL.SDL_GL_MakeCurrent(window, context);
	}

	public static void Pump()
	{
		SDL.SDL_PumpEvents();
	}

	public static IntPtr ProcAddress(string name)
	{
		return SDL.SDL_GL_GetProcAddress(name);
	}
}
