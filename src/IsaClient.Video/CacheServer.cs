using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace IsaClient.Video;

internal static class CacheServer
{
	private static readonly object Gate = new object();

	private static readonly Dictionary<string, KeyValuePair<RangeCache, string>> Served = new Dictionary<string, KeyValuePair<RangeCache, string>>();

	private static TcpListener _listener;

	private static int _port;

	public static string Url(RangeCache cache, string contentType)
	{
		lock (Gate)
		{
			if (_listener == null)
			{
				_listener = new TcpListener(IPAddress.Loopback, 0);
				_listener.Start();
				_port = ((IPEndPoint)_listener.LocalEndpoint).Port;
				new Thread(Accept)
				{
					IsBackground = true,
					Name = "IsaClient Video Cache Server"
				}.Start();
			}
			foreach (KeyValuePair<string, KeyValuePair<RangeCache, string>> entry in Served)
			{
				if (entry.Value.Key == cache)
				{
					return "http://127.0.0.1:" + _port + "/" + entry.Key;
				}
			}
			string id = Guid.NewGuid().ToString("N");
			Served[id] = new KeyValuePair<RangeCache, string>(cache, contentType ?? "video/mp4");
			return "http://127.0.0.1:" + _port + "/" + id;
		}
	}

	private static void Accept()
	{
		while (true)
		{
			TcpClient client;
			try
			{
				client = _listener.AcceptTcpClient();
			}
			catch
			{
				return;
			}
			new Thread(() => Serve(client))
			{
				IsBackground = true,
				Name = "IsaClient Video Cache Request"
			}.Start();
		}
	}

	private static void Serve(TcpClient client)
	{
		using (client)
		{
			try
			{
				client.NoDelay = true;
				NetworkStream network = client.GetStream();
				while (true)
				{
					string request = ReadHeaders(network);
					if (request == null)
					{
						return;
					}
					string[] lines = request.Split(new[] { "\r\n" }, StringSplitOptions.None);
					string[] first = lines[0].Split(' ');
					if (first.Length < 2)
					{
						return;
					}
					string id = first[1].TrimStart('/');
					KeyValuePair<RangeCache, string> served;
					lock (Gate)
					{
						if (!Served.TryGetValue(id, out served))
						{
							Write(network, "HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\n\r\n");
							continue;
						}
					}
					RangeCache cache = served.Key;
					cache.WaitForLength(30000);
					long length = cache.Length;
					if (length <= 0)
					{
						Write(network, "HTTP/1.1 503 Service Unavailable\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
						return;
					}
					long from = 0;
					long to = length - 1;
					bool partial = false;
					foreach (string line in lines)
					{
						if (line.StartsWith("Range:", StringComparison.OrdinalIgnoreCase))
						{
							string value = line.Substring(6).Trim();
							if (value.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase))
							{
								string[] parts = value.Substring(6).Split(',')[0].Split('-');
								if (parts[0].Length > 0)
								{
									from = long.Parse(parts[0]);
									if (parts.Length > 1 && parts[1].Length > 0)
									{
										to = Math.Min(length - 1, long.Parse(parts[1]));
									}
								}
								else if (parts.Length > 1 && parts[1].Length > 0)
								{
									from = Math.Max(0, length - long.Parse(parts[1]));
								}
								partial = true;
							}
						}
					}
					if (from >= length)
					{
						Write(network, "HTTP/1.1 416 Range Not Satisfiable\r\nContent-Range: bytes */" + length + "\r\nContent-Length: 0\r\n\r\n");
						continue;
					}
					StringBuilder header = new StringBuilder();
					header.Append(partial ? "HTTP/1.1 206 Partial Content\r\n" : "HTTP/1.1 200 OK\r\n");
					header.Append("Content-Type: ").Append(served.Value).Append("\r\n");
					header.Append("Accept-Ranges: bytes\r\n");
					header.Append("Content-Length: ").Append(to - from + 1).Append("\r\n");
					if (partial)
					{
						header.Append("Content-Range: bytes ").Append(from).Append('-').Append(to).Append('/').Append(length).Append("\r\n");
					}
					header.Append("\r\n");
					Write(network, header.ToString());
					if (first[0] == "HEAD")
					{
						continue;
					}
					Send(cache, network, from, to);
				}
			}
			catch
			{
			}
		}
	}

	private static void Send(RangeCache cache, NetworkStream network, long from, long to)
	{
		RangeCache.View view = cache.OpenView();
		IntPtr count = Marshal.AllocHGlobal(8);
		try
		{
			view.Seek(from, 0, IntPtr.Zero);
			byte[] buffer = new byte[65536];
			long left = to - from + 1;
			while (left > 0)
			{
				Marshal.WriteInt32(count, 0);
				view.Read(buffer, (int)Math.Min(buffer.Length, left), count);
				int read = Marshal.ReadInt32(count);
				if (read <= 0)
				{
					return;
				}
				network.Write(buffer, 0, read);
				left -= read;
			}
		}
		finally
		{
			Marshal.FreeHGlobal(count);
		}
	}

	private static string ReadHeaders(NetworkStream network)
	{
		List<byte> bytes = new List<byte>();
		while (true)
		{
			int b = network.ReadByte();
			if (b < 0)
			{
				return null;
			}
			bytes.Add((byte)b);
			int n = bytes.Count;
			if (n >= 4 && bytes[n - 4] == 13 && bytes[n - 3] == 10 && bytes[n - 2] == 13 && bytes[n - 1] == 10)
			{
				return Encoding.ASCII.GetString(bytes.ToArray(), 0, n - 4);
			}
			if (n > 65536)
			{
				return null;
			}
		}
	}

	private static void Write(NetworkStream network, string text)
	{
		byte[] bytes = Encoding.ASCII.GetBytes(text);
		network.Write(bytes, 0, bytes.Length);
	}
}
