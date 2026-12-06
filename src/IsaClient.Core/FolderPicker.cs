using System;
using System.Runtime.InteropServices;

namespace IsaClient.Core;

public static class FolderPicker
{
	[ComImport]
	[Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")]
	private class FileOpenDialogClass
	{
	}

	[ComImport]
	[Guid("42f85136-db7e-439c-85f1-e4075d135fc8")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IFileDialog
	{
		[PreserveSig]
		int Show(IntPtr parent);

		void SetFileTypes(uint count, IntPtr filters);

		void SetFileTypeIndex(uint index);

		void GetFileTypeIndex(out uint index);

		void Advise(IntPtr sink, out uint cookie);

		void Unadvise(uint cookie);

		void SetOptions(uint options);

		void GetOptions(out uint options);

		void SetDefaultFolder(IShellItem item);

		void SetFolder(IShellItem item);

		void GetFolder(out IShellItem item);

		void GetCurrentSelection(out IShellItem item);

		void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);

		void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string name);

		void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);

		void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string label);

		void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string label);

		void GetResult(out IShellItem item);
	}

	[ComImport]
	[Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IShellItem
	{
		void BindToHandler(IntPtr bindContext, ref Guid handler, ref Guid interfaceId, out IntPtr result);

		void GetParent(out IShellItem parent);

		void GetDisplayName(uint kind, out IntPtr name);

		void GetAttributes(uint mask, out uint attributes);

		void Compare(IShellItem other, uint hint, out int order);
	}

	[DllImport("shell32", CharSet = CharSet.Unicode, PreserveSig = false)]
	private static extern void SHCreateItemFromParsingName(string path, IntPtr bindContext, ref Guid interfaceId, out IShellItem item);

	public static string Pick(string title, string okLabel, string start)
	{
		try
		{
			IFileDialog dialog = (IFileDialog)new FileOpenDialogClass();
			try
			{
				dialog.GetOptions(out uint options);
				dialog.SetOptions(options | 0x20u | 0x40u | 0x800u);
				dialog.SetTitle(title);
				if (!string.IsNullOrEmpty(okLabel))
				{
					dialog.SetOkButtonLabel(okLabel);
				}
				if (!string.IsNullOrEmpty(start) && System.IO.Directory.Exists(start))
				{
					try
					{
						Guid shellItem = typeof(IShellItem).GUID;
						SHCreateItemFromParsingName(start, IntPtr.Zero, ref shellItem, out IShellItem folder);
						dialog.SetFolder(folder);
					}
					catch
					{
					}
				}
				if (dialog.Show(IntPtr.Zero) != 0)
				{
					return null;
				}
				dialog.GetResult(out IShellItem result);
				result.GetDisplayName(0x80058000u, out IntPtr name);
				try
				{
					return Marshal.PtrToStringUni(name);
				}
				finally
				{
					Marshal.FreeCoTaskMem(name);
				}
			}
			finally
			{
				Marshal.ReleaseComObject(dialog);
			}
		}
		catch (COMException)
		{
			return PickOld(title, start);
		}
		catch (InvalidCastException)
		{
			return PickOld(title, start);
		}
	}

	private static string PickOld(string title, string start)
	{
		using System.Windows.Forms.FolderBrowserDialog dialog = new System.Windows.Forms.FolderBrowserDialog
		{
			Description = title,
			SelectedPath = start ?? "",
			ShowNewFolderButton = false
		};
		return (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK) ? dialog.SelectedPath : null;
	}
}
