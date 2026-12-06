using System;
using Terraria;

namespace IsaClient.Core;

public static class WindowMaximize
{
	public static bool Pending;

	private static int _frames;

	public static void Update()
	{
		if (!Pending || Main.instance == null)
		{
			return;
		}
		if (++_frames < 3)
		{
			return;
		}
		Pending = false;
		if (Main.screenBorderless || Main.graphics.IsFullScreen)
		{
			return;
		}
		try
		{
			SDL3.SDL.SDL_MaximizeWindow(Main.instance.Window.Handle);
		}
		catch (Exception ex)
		{
			ClientLog.LogException(ex);
		}
	}
}
