using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using IsaClient.Core;
using SDL3;

namespace IsaClient.Fna;

public static class FnaBridge
{
	public static void EveryFrame()
	{
		FnaFileDrop.Install();
		FnaWheel.Install();
	}

	public static IntPtr WindowHwnd(IntPtr window)
	{
		return SDL.SDL_GetPointerProperty(SDL.SDL_GetWindowProperties(window), SDL.SDL_PROP_WINDOW_WIN32_HWND_POINTER, IntPtr.Zero);
	}

	public static void Flash(IntPtr window)
	{
		SDL.SDL_FlashWindow(window, SDL.SDL_FlashOperation.SDL_FLASH_UNTIL_FOCUSED);
	}

	public static void Maximize(IntPtr window)
	{
		SDL.SDL_MaximizeWindow(window);
	}

	public static bool IsMaximized(IntPtr window)
	{
		return (SDL.SDL_GetWindowFlags(window) & SDL.SDL_WindowFlags.SDL_WINDOW_MAXIMIZED) != 0;
	}

	public static void GetWindowSize(IntPtr window, out int width, out int height)
	{
		SDL.SDL_GetWindowSize(window, out width, out height);
	}

	public static void SetWindowIcon(IntPtr window, Pixels icon)
	{
		GCHandle pinned = GCHandle.Alloc(icon.Data, GCHandleType.Pinned);
		try
		{
			IntPtr surface = SDL.SDL_CreateSurfaceFrom(icon.Width, icon.Height, SDL.SDL_PixelFormat.SDL_PIXELFORMAT_ABGR8888, pinned.AddrOfPinnedObject(), icon.Width * 4);
			if (surface != IntPtr.Zero)
			{
				SDL.SDL_SetWindowIcon(window, surface);
				SDL.SDL_DestroySurface(surface);
			}
		}
		finally
		{
			pinned.Free();
		}
	}

	public static string ClipboardText
	{
		get
		{
			return SDL.SDL_HasClipboardText() ? (SDL.SDL_GetClipboardText() ?? "") : "";
		}
		set
		{
			SDL.SDL_SetClipboardText(value ?? "");
		}
	}

	public static bool HasClipboardText => SDL.SDL_HasClipboardText();

	public static bool HasClipboardData(string mime)
	{
		return SDL.SDL_HasClipboardData(mime);
	}

	public static byte[] ClipboardData(string mime)
	{
		return FnaClipboard.Data(mime);
	}

	public static void SetClipboardPng(byte[] png)
	{
		FnaClipboard.SetPng(png);
	}

	public unsafe static int ShowMessageBox(string message, string title, string[] buttonLabels, int returnButtonIndex, int cancelButtonIndex, uint iconFlags)
	{
		SDL.SDL_MessageBoxButtonData* ptr = (SDL.SDL_MessageBoxButtonData*)(void*)Marshal.AllocHGlobal(Marshal.SizeOf(typeof(SDL.SDL_MessageBoxButtonData)) * buttonLabels.Length);
		for (int i = 0; i < buttonLabels.Length; i++)
		{
			ptr[i] = new SDL.SDL_MessageBoxButtonData
			{
				flags = ((i == returnButtonIndex) ? SDL.SDL_MessageBoxButtonFlags.SDL_MESSAGEBOX_BUTTON_RETURNKEY_DEFAULT : ((i == cancelButtonIndex) ? SDL.SDL_MessageBoxButtonFlags.SDL_MESSAGEBOX_BUTTON_ESCAPEKEY_DEFAULT : ((SDL.SDL_MessageBoxButtonFlags)0u))),
				buttonID = i,
				text = AllocUtf8(buttonLabels[i])
			};
		}
		SDL.SDL_MessageBoxData data = new SDL.SDL_MessageBoxData
		{
			flags = (SDL.SDL_MessageBoxFlags)(iconFlags | 128u),
			message = AllocUtf8(message),
			title = AllocUtf8(title),
			buttons = ptr,
			numbuttons = buttonLabels.Length
		};
		try
		{
			if (!SDL.SDL_ShowMessageBox(ref data, out var buttonId))
			{
				return -1;
			}
			return buttonId;
		}
		finally
		{
			for (int j = 0; j < buttonLabels.Length; j++)
			{
				Marshal.FreeHGlobal((IntPtr)ptr[j].text);
			}
			Marshal.FreeHGlobal((IntPtr)data.message);
			Marshal.FreeHGlobal((IntPtr)data.title);
			Marshal.FreeHGlobal((IntPtr)ptr);
		}
	}

	public static void HookLogger(Action<string, string> remember)
	{
		Action<string> info = Microsoft.Xna.Framework.FNALoggerEXT.LogInfo;
		Action<string> warn = Microsoft.Xna.Framework.FNALoggerEXT.LogWarn;
		Action<string> error = Microsoft.Xna.Framework.FNALoggerEXT.LogError;
		Microsoft.Xna.Framework.FNALoggerEXT.LogInfo = msg =>
		{
			remember("info", msg);
			info?.Invoke(msg);
		};
		Microsoft.Xna.Framework.FNALoggerEXT.LogWarn = msg =>
		{
			remember("warn", msg);
			warn?.Invoke(msg);
		};
		Microsoft.Xna.Framework.FNALoggerEXT.LogError = msg =>
		{
			remember("error", msg);
			error?.Invoke(msg);
		};
	}

	public static bool VoiceState(IntPtr voice, out ulong samples, out int buffers)
	{
		FAudio.FAudioSourceVoice_GetState(voice, out FAudio.FAudioVoiceState state, 0u);
		samples = state.SamplesPlayed;
		buffers = (int)state.BuffersQueued;
		return true;
	}

	private unsafe static byte* AllocUtf8(string s)
	{
		byte[] bytes = Encoding.UTF8.GetBytes(s + "\0");
		byte* ptr = (byte*)(void*)Marshal.AllocHGlobal(bytes.Length);
		Marshal.Copy(bytes, 0, (IntPtr)ptr, bytes.Length);
		return ptr;
	}

	internal unsafe static string Utf8(byte* text)
	{
		int length = 0;
		while (text[length] != 0)
		{
			length++;
		}
		return Encoding.UTF8.GetString(text, length);
	}
}

internal static class FnaClipboard
{
	private static SDL.SDL_ClipboardDataCallback _data;

	private static SDL.SDL_ClipboardCleanupCallback _cleanup;

	private static byte[] _png;

	private static IntPtr _mime;

	private static IntPtr _buffer;

	public unsafe static void SetPng(byte[] png)
	{
		_png = png;
		_data ??= Provide;
		_cleanup ??= delegate
		{
		};
		if (_mime == IntPtr.Zero)
		{
			byte[] mime = Encoding.ASCII.GetBytes("image/png\0");
			IntPtr text = Marshal.AllocHGlobal(mime.Length);
			Marshal.Copy(mime, 0, text, mime.Length);
			_mime = Marshal.AllocHGlobal(IntPtr.Size);
			Marshal.WriteIntPtr(_mime, text);
		}
		SDL.SDL_SetClipboardData(_data, _cleanup, IntPtr.Zero, _mime, (UIntPtr)1u);
	}

	private unsafe static IntPtr Provide(IntPtr userdata, byte* mimeType, IntPtr size)
	{
		byte[] png = _png;
		if (png == null)
		{
			Marshal.WriteIntPtr(size, IntPtr.Zero);
			return IntPtr.Zero;
		}
		if (_buffer != IntPtr.Zero)
		{
			Marshal.FreeHGlobal(_buffer);
		}
		_buffer = Marshal.AllocHGlobal(png.Length);
		Marshal.Copy(png, 0, _buffer, png.Length);
		Marshal.WriteIntPtr(size, (IntPtr)png.Length);
		return _buffer;
	}

	public static byte[] Data(string mime)
	{
		if (!SDL.SDL_HasClipboardData(mime))
		{
			return null;
		}
		IntPtr data = SDL.SDL_GetClipboardData(mime, out UIntPtr size);
		if (data == IntPtr.Zero)
		{
			return null;
		}
		try
		{
			byte[] bytes = new byte[(int)(ulong)size];
			Marshal.Copy(data, bytes, 0, bytes.Length);
			return bytes;
		}
		finally
		{
			SDL.SDL_free(data);
		}
	}
}

internal static class FnaWheel
{
	private static readonly FieldInfo WheelField = typeof(Microsoft.Xna.Framework.Input.Mouse).GetField("INTERNAL_MouseWheel", BindingFlags.Static | BindingFlags.NonPublic);

	private static SDL.SDL_EventFilter _watch;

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
			SDL.SDL_AddEventWatch(_watch, IntPtr.Zero);
		}
		catch (Exception ex)
		{
			ClientLog.LogException(ex);
		}
	}

	private unsafe static SDL.SDL_EventFilter Watch()
	{
		return OnSdlEvent;
	}

	private unsafe static bool OnSdlEvent(IntPtr userdata, SDL.SDL_Event* evt)
	{
		try
		{
			if ((SDL.SDL_EventType)evt->type == SDL.SDL_EventType.SDL_EVENT_MOUSE_WHEEL)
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

internal static class FnaFileDrop
{
	private static SDL.SDL_EventFilter _watch;

	private static readonly System.Collections.Generic.List<string> _dropped = new System.Collections.Generic.List<string>();

	public static void Install()
	{
		if (_watch != null || Terraria.Main.instance == null)
		{
			return;
		}
		try
		{
			_watch = Watch();
			SDL.SDL_SetEventEnabled((uint)SDL.SDL_EventType.SDL_EVENT_DROP_FILE, true);
			SDL.SDL_AddEventWatch(_watch, IntPtr.Zero);
		}
		catch (Exception ex)
		{
			ClientLog.LogException(ex);
		}
	}

	private unsafe static SDL.SDL_EventFilter Watch()
	{
		return OnSdlEvent;
	}

	private unsafe static bool OnSdlEvent(IntPtr userdata, SDL.SDL_Event* evt)
	{
		try
		{
			SDL.SDL_EventType type = (SDL.SDL_EventType)evt->type;
			if (type == SDL.SDL_EventType.SDL_EVENT_DROP_BEGIN)
			{
				lock (_dropped)
				{
					_dropped.Clear();
				}
			}
			else if (type == SDL.SDL_EventType.SDL_EVENT_DROP_FILE && evt->drop.data != null)
			{
				string path = FnaBridge.Utf8(evt->drop.data);
				lock (_dropped)
				{
					_dropped.Add(path);
				}
			}
			else if (type == SDL.SDL_EventType.SDL_EVENT_DROP_COMPLETE)
			{
				string[] files;
				lock (_dropped)
				{
					files = _dropped.ToArray();
					_dropped.Clear();
				}
				if (files.Length != 0)
				{
					IsaClient.Menu.FileDrop.Dropped(files);
				}
			}
		}
		catch
		{
		}
		return true;
	}
}
