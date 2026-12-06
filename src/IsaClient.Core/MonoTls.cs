using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;

namespace IsaClient.Core;

public static class MonoTls
{
	private static readonly string[] Bundles =
	{
		"/etc/ssl/certs/ca-certificates.crt",
		"/etc/pki/tls/certs/ca-bundle.crt",
		"/etc/ssl/ca-bundle.pem",
		"/etc/pki/ca-trust/extracted/pem/tls-ca-bundle.pem",
		"/etc/ssl/cert.pem",
		"/usr/local/share/certs/ca-root-nss.crt",
		"/etc/certs/ca-certificates.crt"
	};

	public static void Setup()
	{
		if (!HostOS.IsMono || !HostOS.IsLinux)
		{
			return;
		}
		try
		{
			NativeLibs.Load("libmono-btls-shared", "libmono-btls-shared.so");
		}
		catch (Exception ex)
		{
			Console.WriteLine("[IsaClient] TLS library: " + ex.Message);
		}
		try
		{
			SyncRoots();
		}
		catch (Exception ex)
		{
			Console.WriteLine("[IsaClient] Certificates: " + ex.Message);
		}
		try
		{
			ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
		}
		catch
		{
		}
	}

	private static string TrustFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ".mono", "new-certs", "Trust");

	private static void SyncRoots()
	{
		string marker = Path.Combine(TrustFolder, ".isaclient-sync");
		if (File.Exists(marker) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(marker)).TotalDays < 14 && Directory.GetFiles(TrustFolder, "*.0").Length > 20)
		{
			return;
		}
		string pem = SystemRoots();
		if (string.IsNullOrEmpty(pem))
		{
			return;
		}
		Assembly security = Assembly.Load("Mono.Security");
		Type manager = security.GetType("Mono.Security.X509.X509StoreManager", throwOnError: true);
		object stores = manager.GetProperty("NewCurrentUser", BindingFlags.Public | BindingFlags.Static).GetValue(null, null);
		object trusted = stores.GetType().GetProperty("TrustedRoot").GetValue(stores, null);
		Type certificate = security.GetType("Mono.Security.X509.X509Certificate", throwOnError: true);
		MethodInfo import = trusted.GetType().GetMethod("Import", new[] { certificate });
		int imported = 0;
		foreach (byte[] der in Certificates(pem))
		{
			try
			{
				import.Invoke(trusted, new[] { Activator.CreateInstance(certificate, der) });
				imported++;
			}
			catch
			{
			}
		}
		if (imported > 0)
		{
			Directory.CreateDirectory(TrustFolder);
			File.WriteAllText(marker, imported.ToString());
		}
	}

	private static string SystemRoots()
	{
		foreach (string bundle in Bundles)
		{
			try
			{
				if (File.Exists(bundle))
				{
					return File.ReadAllText(bundle);
				}
			}
			catch
			{
			}
		}
		try
		{
			StringBuilder all = new StringBuilder();
			foreach (string file in Directory.GetFiles("/etc/ssl/certs", "*.pem"))
			{
				all.Append(File.ReadAllText(file)).Append('\n');
			}
			return all.ToString();
		}
		catch
		{
			return null;
		}
	}

	private static IEnumerable<byte[]> Certificates(string pem)
	{
		const string begin = "-----BEGIN CERTIFICATE-----";
		const string end = "-----END CERTIFICATE-----";
		int at = 0;
		while ((at = pem.IndexOf(begin, at, StringComparison.Ordinal)) >= 0)
		{
			int stop = pem.IndexOf(end, at, StringComparison.Ordinal);
			if (stop < 0)
			{
				yield break;
			}
			byte[] der = null;
			try
			{
				der = Convert.FromBase64String(pem.Substring(at + begin.Length, stop - at - begin.Length).Replace("\r", "").Replace("\n", "").Trim());
			}
			catch
			{
			}
			if (der != null)
			{
				yield return der;
			}
			at = stop + end.Length;
		}
	}
}
