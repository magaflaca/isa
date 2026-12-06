using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using SDL3;
using Terraria;

namespace IsaClient.Core;

public sealed class FileFilter
{
	public readonly string Name;

	public readonly string[] Extensions;

	public FileFilter(string name, params string[] extensions)
	{
		Name = name;
		Extensions = extensions.Select((string e) => e.TrimStart('*', '.').ToLowerInvariant()).Where((string e) => e.Length > 0).ToArray();
	}

	public bool AllFiles => Extensions.Length == 0 || Extensions.Contains("*");
}

public static class Desktop
{
	private static SDL.SDL_ClipboardDataCallback _clipboardData;

	private static SDL.SDL_ClipboardCleanupCallback _clipboardCleanup;

	private static byte[] _clipboardPng;

	private static IntPtr _clipboardMime;

	public static IntPtr WindowHandle
	{
		get
		{
			try
			{
				IntPtr window = Main.instance?.Window?.Handle ?? IntPtr.Zero;
				if (window == IntPtr.Zero || !HostOS.IsWindows)
				{
					return IntPtr.Zero;
				}
				return SDL.SDL_GetPointerProperty(SDL.SDL_GetWindowProperties(window), SDL.SDL_PROP_WINDOW_WIN32_HWND_POINTER, IntPtr.Zero);
			}
			catch
			{
				return IntPtr.Zero;
			}
		}
	}

	public static string Pictures => Folder(Environment.SpecialFolder.MyPictures);

	public static string Documents => Folder(Environment.SpecialFolder.MyDocuments);

	private static string Folder(Environment.SpecialFolder folder)
	{
		try
		{
			string path = Environment.GetFolderPath(folder);
			if (!string.IsNullOrEmpty(path) && Directory.Exists(path))
			{
				return path;
			}
		}
		catch
		{
		}
		return Environment.GetEnvironmentVariable("HOME") ?? "";
	}

	public static void OpenFiles(string title, FileFilter[] filters, bool multiple, string folder, Action<string[]> done)
	{
		Run(delegate
		{
			string[] result = HostOS.IsWindows ? WindowsDialogs.Open(title, filters, multiple, folder, WindowHandle) : UnixDialogs.Open(title, filters, multiple, folder);
			return (result != null && result.Length > 0) ? result : null;
		}, done);
	}

	public static void OpenFile(string title, FileFilter[] filters, string folder, Action<string> done)
	{
		OpenFiles(title, filters, multiple: false, folder, delegate(string[] files)
		{
			done(files?.FirstOrDefault());
		});
	}

	public static void SaveFile(string title, string defaultName, FileFilter[] filters, string folder, Action<string> done)
	{
		Run(() => HostOS.IsWindows ? WindowsDialogs.Save(title, defaultName, filters, folder, WindowHandle) : UnixDialogs.Save(title, defaultName, filters, folder), done);
	}

	private static void Run<T>(Func<T> dialog, Action<T> done) where T : class
	{
		Thread thread = new Thread((ThreadStart)delegate
		{
			T result = null;
			try
			{
				result = dialog();
			}
			catch (Exception ex)
			{
				ClientLog.LogException(ex);
			}
			Main.QueueMainThreadAction(delegate
			{
				done(result);
			});
		});
		if (HostOS.IsWindows)
		{
			thread.SetApartmentState(ApartmentState.STA);
		}
		thread.IsBackground = true;
		thread.Start();
	}

	public static void Open(string pathOrUrl)
	{
		try
		{
			switch (HostOS.Kind)
			{
			case HostKind.Windows:
				if (Directory.Exists(pathOrUrl))
				{
					Process.Start("explorer.exe", "\"" + pathOrUrl + "\"");
				}
				else
				{
					Process.Start(new ProcessStartInfo(pathOrUrl)
					{
						UseShellExecute = true
					});
				}
				break;
			case HostKind.Mac:
				Process.Start("open", "\"" + pathOrUrl + "\"");
				break;
			default:
				Process.Start("xdg-open", "\"" + pathOrUrl + "\"");
				break;
			}
		}
		catch (Exception ex)
		{
			ClientLog.LogException(ex);
		}
	}

	public static void Reveal(string file)
	{
		try
		{
			switch (HostOS.Kind)
			{
			case HostKind.Windows:
				Process.Start("explorer.exe", "/select,\"" + file + "\"");
				break;
			case HostKind.Mac:
				Process.Start("open", "-R \"" + file + "\"");
				break;
			default:
				Open(Path.GetDirectoryName(file));
				break;
			}
		}
		catch (Exception ex)
		{
			ClientLog.LogException(ex);
		}
	}

	public static string ClipboardText
	{
		get
		{
			try
			{
				return SDL.SDL_HasClipboardText() ? (SDL.SDL_GetClipboardText() ?? "") : "";
			}
			catch
			{
				return "";
			}
		}
		set
		{
			try
			{
				SDL.SDL_SetClipboardText(value ?? "");
			}
			catch (Exception ex)
			{
				ClientLog.LogException(ex);
			}
		}
	}

	public static bool HasClipboardText
	{
		get
		{
			try
			{
				return SDL.SDL_HasClipboardText();
			}
			catch
			{
				return false;
			}
		}
	}

	public static bool HasClipboardImage
	{
		get
		{
			try
			{
				if (HostOS.IsWindows)
				{
					return WindowsClipboard.HasImage();
				}
				return SDL.SDL_HasClipboardData("image/png") || SDL.SDL_HasClipboardData("image/jpeg") || SDL.SDL_HasClipboardData("image/bmp");
			}
			catch
			{
				return false;
			}
		}
	}

	public static Pixels ClipboardImage()
	{
		try
		{
			if (HostOS.IsWindows)
			{
				return WindowsClipboard.Image();
			}
			foreach (string mime in new[] { "image/png", "image/jpeg", "image/bmp", "image/gif" })
			{
				byte[] data = ClipboardData(mime);
				if (data != null && data.Length > 0)
				{
					Pixels pixels = Pixels.TryDecode(data);
					if (pixels != null)
					{
						return pixels;
					}
				}
			}
		}
		catch (Exception ex)
		{
			ClientLog.LogException(ex);
		}
		return null;
	}

	public static byte[] ClipboardPng()
	{
		return ClipboardImage()?.ToPng();
	}

	public unsafe static void SetClipboardImage(Pixels pixels)
	{
		try
		{
			if (HostOS.IsWindows)
			{
				WindowsClipboard.SetImage(pixels);
				return;
			}
			_clipboardPng = pixels.ToPng();
			_clipboardData ??= ProvideClipboard;
			_clipboardCleanup ??= delegate
			{
			};
			if (_clipboardMime == IntPtr.Zero)
			{
				byte[] mime = Encoding.ASCII.GetBytes("image/png\0");
				IntPtr text = Marshal.AllocHGlobal(mime.Length);
				Marshal.Copy(mime, 0, text, mime.Length);
				_clipboardMime = Marshal.AllocHGlobal(IntPtr.Size);
				Marshal.WriteIntPtr(_clipboardMime, text);
			}
			SDL.SDL_SetClipboardData(_clipboardData, _clipboardCleanup, IntPtr.Zero, _clipboardMime, (UIntPtr)1u);
		}
		catch (Exception ex)
		{
			ClientLog.LogException(ex);
		}
	}

	private static IntPtr _clipboardBuffer;

	private unsafe static IntPtr ProvideClipboard(IntPtr userdata, byte* mimeType, IntPtr size)
	{
		byte[] png = _clipboardPng;
		if (png == null)
		{
			Marshal.WriteIntPtr(size, IntPtr.Zero);
			return IntPtr.Zero;
		}
		if (_clipboardBuffer != IntPtr.Zero)
		{
			Marshal.FreeHGlobal(_clipboardBuffer);
		}
		_clipboardBuffer = Marshal.AllocHGlobal(png.Length);
		Marshal.Copy(png, 0, _clipboardBuffer, png.Length);
		Marshal.WriteIntPtr(size, (IntPtr)png.Length);
		return _clipboardBuffer;
	}

	public static string[] ClipboardFiles()
	{
		try
		{
			if (HostOS.IsWindows)
			{
				return WindowsClipboard.Files();
			}
			byte[] data = ClipboardData("text/uri-list");
			if (data == null)
			{
				return new string[0];
			}
			List<string> files = new List<string>();
			foreach (string line in Encoding.UTF8.GetString(data).Split('\n'))
			{
				string uri = line.Trim().TrimEnd('\0');
				if (uri.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
				{
					try
					{
						string path = Uri.UnescapeDataString(new Uri(uri).AbsolutePath);
						if (File.Exists(path) || Directory.Exists(path))
						{
							files.Add(path);
						}
					}
					catch
					{
					}
				}
			}
			return files.ToArray();
		}
		catch
		{
			return new string[0];
		}
	}

	private static byte[] ClipboardData(string mime)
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

internal static class WindowsDialogs
{
	private sealed class Owner : System.Windows.Forms.IWin32Window
	{
		public IntPtr Handle { get; }

		public Owner(IntPtr handle)
		{
			Handle = handle;
		}
	}

	private static string Filter(FileFilter[] filters)
	{
		if (filters == null || filters.Length == 0)
		{
			return "All files|*.*";
		}
		return string.Join("|", filters.Select((FileFilter f) => f.Name + "|" + (f.AllFiles ? "*.*" : string.Join(";", f.Extensions.Select((string e) => "*." + e)))));
	}

	public static string[] Open(string title, FileFilter[] filters, bool multiple, string folder, IntPtr owner)
	{
		using System.Windows.Forms.OpenFileDialog dialog = new System.Windows.Forms.OpenFileDialog
		{
			Title = title,
			Multiselect = multiple,
			Filter = Filter(filters),
			InitialDirectory = folder ?? ""
		};
		System.Windows.Forms.DialogResult result = (owner != IntPtr.Zero) ? dialog.ShowDialog(new Owner(owner)) : dialog.ShowDialog();
		return (result == System.Windows.Forms.DialogResult.OK) ? dialog.FileNames : null;
	}

	public static string Save(string title, string defaultName, FileFilter[] filters, string folder, IntPtr owner)
	{
		using System.Windows.Forms.SaveFileDialog dialog = new System.Windows.Forms.SaveFileDialog
		{
			Title = title,
			FileName = defaultName ?? "",
			Filter = Filter(filters),
			InitialDirectory = folder ?? "",
			OverwritePrompt = true
		};
		System.Windows.Forms.DialogResult result = (owner != IntPtr.Zero) ? dialog.ShowDialog(new Owner(owner)) : dialog.ShowDialog();
		return (result == System.Windows.Forms.DialogResult.OK) ? dialog.FileName : null;
	}
}

internal static class WindowsClipboard
{
	private static T Sta<T>(Func<T> work)
	{
		if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
		{
			return work();
		}
		T result = default(T);
		Exception error = null;
		Thread thread = new Thread((ThreadStart)delegate
		{
			try
			{
				result = work();
			}
			catch (Exception ex)
			{
				error = ex;
			}
		});
		thread.SetApartmentState(ApartmentState.STA);
		thread.Start();
		thread.Join(5000);
		if (error != null)
		{
			throw error;
		}
		return result;
	}

	public static bool HasImage()
	{
		return Sta(() => System.Windows.Forms.Clipboard.ContainsImage() || System.Windows.Forms.Clipboard.ContainsData("PNG"));
	}

	public static Pixels Image()
	{
		return Sta(delegate
		{
			System.Windows.Forms.IDataObject data = System.Windows.Forms.Clipboard.GetDataObject();
			if (data == null)
			{
				return null;
			}
			if (data.GetDataPresent("PNG") && data.GetData("PNG") is MemoryStream png)
			{
				Pixels pixels = Pixels.TryDecode(png.ToArray());
				if (pixels != null)
				{
					return pixels;
				}
			}
			if (!System.Windows.Forms.Clipboard.ContainsImage())
			{
				return null;
			}
			using System.Drawing.Image image = System.Windows.Forms.Clipboard.GetImage();
			if (image == null)
			{
				return null;
			}
			using MemoryStream stream = new MemoryStream();
			image.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
			return Pixels.TryDecode(stream.ToArray());
		});
	}

	public static void SetImage(Pixels pixels)
	{
		byte[] png = pixels.ToPng();
		Sta(delegate
		{
			using MemoryStream stream = new MemoryStream(png);
			using System.Drawing.Bitmap bitmap = new System.Drawing.Bitmap(stream);
			System.Windows.Forms.DataObject data = new System.Windows.Forms.DataObject();
			data.SetImage(bitmap);
			data.SetData("PNG", false, new MemoryStream(png));
			System.Windows.Forms.Clipboard.SetDataObject(data, copy: true);
			return true;
		});
	}

	public static string[] Files()
	{
		return Sta(() => System.Windows.Forms.Clipboard.ContainsFileDropList() ? System.Windows.Forms.Clipboard.GetFileDropList().Cast<string>().ToArray() : new string[0]);
	}
}

internal static class UnixDialogs
{
	public static string[] Open(string title, FileFilter[] filters, bool multiple, string folder)
	{
		string[] picked = Nfd(() =>
		{
			if (multiple)
			{
				if (nativefiledialog.NFD_OpenDialogMultiple(NfdFilter(filters), folder, out nativefiledialog.nfdpathset_t set) != nativefiledialog.nfdresult_t.NFD_OKAY)
				{
					return new string[0];
				}
				try
				{
					long count = (long)nativefiledialog.NFD_PathSet_GetCount(ref set);
					string[] files = new string[count];
					for (long i = 0; i < count; i++)
					{
						files[i] = nativefiledialog.NFD_PathSet_GetPath(ref set, (IntPtr)i);
					}
					return files;
				}
				finally
				{
					nativefiledialog.NFD_PathSet_Free(ref set);
				}
			}
			return (nativefiledialog.NFD_OpenDialog(NfdFilter(filters), folder, out string path) == nativefiledialog.nfdresult_t.NFD_OKAY) ? new[] { path } : new string[0];
		});
		if (picked != null)
		{
			return picked;
		}
		string output = Fallback(title, filters, multiple, folder, null, save: false);
		if (output == null)
		{
			return null;
		}
		return output.Split(new[] { '\n', '|' }, StringSplitOptions.RemoveEmptyEntries).Select((string s) => s.Trim()).Where((string s) => s.Length > 0).ToArray();
	}

	public static string Save(string title, string defaultName, FileFilter[] filters, string folder)
	{
		string[] picked = Nfd(() => (nativefiledialog.NFD_SaveDialog(NfdFilter(filters), folder, out string path) == nativefiledialog.nfdresult_t.NFD_OKAY) ? new[] { path } : new string[0]);
		string file = (picked != null) ? picked.FirstOrDefault() : Fallback(title, filters, multiple: false, folder, defaultName, save: true)?.Trim();
		if (string.IsNullOrEmpty(file))
		{
			return null;
		}
		FileFilter first = filters?.FirstOrDefault((FileFilter f) => !f.AllFiles);
		if (first != null && Path.GetExtension(file).Length == 0)
		{
			file += "." + first.Extensions[0];
		}
		return file;
	}

	private static string[] Nfd(Func<string[]> dialog)
	{
		try
		{
			return dialog();
		}
		catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException || ex is BadImageFormatException)
		{
			return null;
		}
	}

	private static string NfdFilter(FileFilter[] filters)
	{
		if (filters == null)
		{
			return null;
		}
		string list = string.Join(";", filters.Where((FileFilter f) => !f.AllFiles).Select((FileFilter f) => string.Join(",", f.Extensions)));
		return (list.Length > 0) ? list : null;
	}

	private static string Fallback(string title, FileFilter[] filters, bool multiple, string folder, string defaultName, bool save)
	{
		string start = Path.Combine(folder ?? "", defaultName ?? "");
		if (HostOS.IsMac)
		{
			string script = save ? ("POSIX path of (choose file name with prompt \"" + Escape(title) + "\" default name \"" + Escape(defaultName ?? "") + "\")") : ("set picked to choose file with prompt \"" + Escape(title) + "\"" + (multiple ? " with multiple selections allowed" : "") + "\nset out to \"\"\nrepeat with f in (picked as list)\nset out to out & POSIX path of f & \"\\n\"\nend repeat\nreturn out");
			string file = Path.Combine(Path.GetTempPath(), "isaclient-dialog-" + Guid.NewGuid().ToString("N") + ".applescript");
			try
			{
				File.WriteAllText(file, script);
				return Capture("osascript", "\"" + file + "\"");
			}
			finally
			{
				try
				{
					File.Delete(file);
				}
				catch
				{
				}
			}
		}
		StringBuilder args = new StringBuilder("--file-selection --title=\"" + Escape(title) + "\"");
		if (multiple)
		{
			args.Append(" --multiple --separator=\"|\"");
		}
		if (save)
		{
			args.Append(" --save --confirm-overwrite");
		}
		if (start.Length > 0)
		{
			args.Append(" --filename=\"" + Escape(start) + "\"");
		}
		foreach (FileFilter filter in filters ?? new FileFilter[0])
		{
			args.Append(" --file-filter=\"" + Escape(filter.Name) + " | " + (filter.AllFiles ? "*" : string.Join(" ", filter.Extensions.Select((string e) => "*." + e))) + "\"");
		}
		string zenity = Capture("zenity", args.ToString());
		if (zenity != null)
		{
			return zenity;
		}
		return Capture("kdialog", (save ? "--getsavefilename " : (multiple ? "--multiple --separate-output --getopenfilename " : "--getopenfilename ")) + "\"" + Escape((folder ?? ".") + "/" + (defaultName ?? "")) + "\"");
	}

	private static string Escape(string text)
	{
		return (text ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
	}

	private static string Capture(string program, string arguments)
	{
		try
		{
			using Process process = Process.Start(new ProcessStartInfo(program, arguments)
			{
				UseShellExecute = false,
				RedirectStandardOutput = true,
				CreateNoWindow = true
			});
			string output = process.StandardOutput.ReadToEnd();
			process.WaitForExit();
			return (process.ExitCode == 0 && output.Trim().Length > 0) ? output.Trim() : null;
		}
		catch
		{
			return null;
		}
	}
}
