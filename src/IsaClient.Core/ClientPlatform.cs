using System;
using System.Reflection;
using ReLogic.Localization.IME;
using ReLogic.OS;

namespace IsaClient.Core;

public sealed class ClientPlatform : Platform
{
	private static readonly Assembly ReLogicAssembly = typeof(Platform).Assembly;

	private ClientPlatform(PlatformType type, string folder)
		: base(type)
	{
		RegisterService((IClipboard)Make("ReLogic.OS.Linux.Clipboard"));
		RegisterService((IPathService)Make("ReLogic.OS." + folder + ".PathService"));
		RegisterService((IWindowService)Make((type == PlatformType.OSX) ? "ReLogic.OS.OSX.WindowService" : "ReLogic.OS.Linux.WindowService"));
		RegisterService((IImeService)Make("ReLogic.Localization.IME.UnsupportedPlatformIme"));
	}

	public override void InitializeClientServices(IntPtr windowHandle)
	{
		RegisterService((IImeService)Make("ReLogic.Localization.IME.FnaIme"));
	}

	public static void Install()
	{
		PlatformType wanted = HostOS.Kind switch
		{
			HostKind.Mac => PlatformType.OSX,
			HostKind.Linux => PlatformType.Linux,
			_ => PlatformType.Windows
		};
		if (Platform.Current is ClientPlatform || (Platform.Current.Type == wanted && wanted == PlatformType.Linux))
		{
			return;
		}
		string folder = wanted switch
		{
			PlatformType.OSX => "OSX",
			PlatformType.Linux => "Linux",
			_ => "Windows"
		};
		ClientPlatform platform = new ClientPlatform(wanted, folder);
		FieldInfo field = typeof(Platform).GetField("Current", BindingFlags.Static | BindingFlags.Public);
		field.SetValue(null, platform);
		if (!(Platform.Current is ClientPlatform))
		{
			throw new InvalidOperationException("Could not set up the " + HostOS.Name + " platform");
		}
	}

	private static object Make(string typeName)
	{
		Type type = ReLogicAssembly.GetType(typeName, throwOnError: true);
		return Activator.CreateInstance(type, nonPublic: true);
	}
}
