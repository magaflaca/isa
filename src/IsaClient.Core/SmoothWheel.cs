using System;
using System.Reflection;

namespace IsaClient.Core;

public static class SmoothWheel
{
	private static readonly FieldInfo WheelField = typeof(Microsoft.Xna.Framework.Input.Mouse).GetField("INTERNAL_MouseWheel", BindingFlags.Static | BindingFlags.NonPublic);

	private static SDL3.SDL.SDL_EventFilter _watch;

	private static float _rest;

	public static void Install()
	{
		if (_watch != null || WheelField == null)
		{
			return;
		}
		try
		{
			_watch = Watch();
			SDL3.SDL.SDL_AddEventWatch(_watch, IntPtr.Zero);
		}
		catch (Exception ex)
		{
			ClientLog.LogException(ex);
		}
	}

	private unsafe static SDL3.SDL.SDL_EventFilter Watch()
	{
		return OnSdlEvent;
	}

	private unsafe static bool OnSdlEvent(IntPtr userdata, SDL3.SDL.SDL_Event* evt)
	{
		try
		{
			if ((SDL3.SDL.SDL_EventType)evt->type == SDL3.SDL.SDL_EventType.SDL_EVENT_MOUSE_WHEEL)
			{
				float y = evt->wheel.y;
				float missing = y * 120f - (int)y * 120 + _rest;
				int add = (int)missing;
				_rest = missing - add;
				if (add != 0)
				{
					WheelField.SetValue(null, (int)WheelField.GetValue(null) + add);
				}
			}
		}
		catch
		{
		}
		return true;
	}
}
