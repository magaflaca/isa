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
			IsaClient.Fna.FnaBridge.Maximize(Main.instance.Window.Handle);
		}
		catch (Exception ex)
		{
			ClientLog.LogException(ex);
		}
	}
}
