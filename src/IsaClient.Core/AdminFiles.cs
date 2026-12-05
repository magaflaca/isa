using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace IsaClient.Core;

public static class AdminFiles
{
	public static bool CanWrite(string folder)
	{
		try
		{
			string probe = Path.Combine(folder, ".isawrite-" + Guid.NewGuid().ToString("N"));
			File.WriteAllBytes(probe, new byte[0]);
			File.Delete(probe);
			return true;
		}
		catch
		{
			return false;
		}
	}

	public static string Copy(string from, string to)
	{
		return "copy /y " + Quote(from) + " " + Quote(to) + " >nul";
	}

	public static string Replace(string target, string old)
	{
		return "if exist " + Quote(old) + " del /f /q " + Quote(old) + "\r\nif exist " + Quote(target) + " move /y " + Quote(target) + " " + Quote(old) + " >nul";
	}

	public static bool Run(IEnumerable<string> commands)
	{
		string script = Path.Combine(Path.GetTempPath(), "isaclient-" + Guid.NewGuid().ToString("N") + ".cmd");
		try
		{
			StringBuilder text = new StringBuilder("@echo off\r\nchcp 65001 >nul\r\n");
			foreach (string command in commands)
			{
				text.Append(command).Append("\r\nif errorlevel 1 exit /b 1\r\n");
			}
			text.Append("exit /b 0\r\n");
			File.WriteAllText(script, text.ToString(), new UTF8Encoding(false));
			using Process process = Process.Start(new ProcessStartInfo("cmd.exe", "/c " + Quote(script))
			{
				Verb = "runas",
				UseShellExecute = true,
				WindowStyle = ProcessWindowStyle.Hidden
			});
			if (process == null)
			{
				return false;
			}
			process.WaitForExit();
			return process.ExitCode == 0;
		}
		catch (Exception)
		{
			return false;
		}
		finally
		{
			try
			{
				File.Delete(script);
			}
			catch
			{
			}
		}
	}

	private static string Quote(string path)
	{
		return "\"" + path + "\"";
	}
}
