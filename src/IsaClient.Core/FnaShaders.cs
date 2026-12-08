using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using ReLogic.Content;
using ReLogic.Content.Sources;

namespace IsaClient.Core;

public sealed class FnaShaders : IContentSource
{
	private static readonly string[] Names = { "PixelShader", "TileShader", "ScreenShader" };

	private readonly HashSet<string> _rejected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	public IContentValidator ContentValidator { get; set; }

	public string FileWatcherPath => null;

	public bool HasAsset(string assetName)
	{
		if (Engine.IsXna)
		{
			return false;
		}
		string name = Clean(assetName);
		return !_rejected.Contains(name) && Array.IndexOf(Names, name) >= 0;
	}

	public List<string> GetAllAssetsStartingWith(string assetNameStart)
	{
		List<string> list = new List<string>();
		if (Engine.IsXna)
		{
			return list;
		}
		string start = Clean(assetNameStart);
		foreach (string name in Names)
		{
			if (name.StartsWith(start, StringComparison.OrdinalIgnoreCase))
			{
				list.Add(name + ".xnb");
			}
		}
		return list;
	}

	public string GetExtension(string assetName)
	{
		return ".xnb";
	}

	public Stream OpenStream(string assetName)
	{
		Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("IsaClient.Shaders." + Clean(assetName) + ".xnb");
		if (stream == null)
		{
			throw AssetLoadException.FromMissingAsset(assetName);
		}
		return stream;
	}

	public void RejectAsset(string assetName, IRejectionReason reason)
	{
		_rejected.Add(Clean(assetName));
	}

	public void ClearRejections()
	{
		_rejected.Clear();
	}

	public bool TryGetRejections(List<string> rejectionReasons)
	{
		return false;
	}

	public void Refresh()
	{
	}

	private static string Clean(string assetName)
	{
		string name = (assetName ?? "").Replace('/', '\\').Trim('\\');
		if (name.EndsWith(".xnb", StringComparison.OrdinalIgnoreCase))
		{
			name = name.Substring(0, name.Length - 4);
		}
		return name;
	}
}
