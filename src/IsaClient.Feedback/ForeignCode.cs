using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using IsaClient.Plugins;

namespace IsaClient.Feedback;

internal static class ForeignCode
{
	public static string Summary()
	{
		Assembly client = typeof(ForeignCode).Assembly;
		string[] embedded = IsaClient.Core.Embedded.Names;
		HashSet<Assembly> plugins = new HashSet<Assembly>(PluginLoader.Entries.Where(e => e.Assembly != null).Select(e => e.Assembly));
		List<string> names = new List<string>();
		foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
		{
			if (assembly == client || assembly.IsDynamic || assembly.GlobalAssemblyCache || plugins.Contains(assembly))
			{
				continue;
			}
			string name = assembly.GetName().Name;
			if (!embedded.Any(r => r.EndsWith("." + name + ".dll", StringComparison.OrdinalIgnoreCase) || r.EndsWith("." + name + "Xna.dll", StringComparison.OrdinalIgnoreCase)))
			{
				names.Add(name);
			}
		}
		return string.Join(", ", names.Distinct().OrderBy(n => n));
	}
}
