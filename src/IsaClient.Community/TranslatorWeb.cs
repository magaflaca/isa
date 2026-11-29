using System.IO;
using System.Net;
using System.Text;

namespace IsaClient.Community;

internal static class TranslatorWeb
{
	public static string Get(string url, string service, out int status)
	{
		ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
		HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
		request.Timeout = 12000;
		request.UserAgent = "IsaClient";
		try
		{
			using HttpWebResponse response = (HttpWebResponse)request.GetResponse();
			status = (int)response.StatusCode;
			return Read(response);
		}
		catch (WebException ex) when (ex.Response is HttpWebResponse error)
		{
			using (error)
			{
				status = (int)error.StatusCode;
				try
				{
					return Read(error);
				}
				catch
				{
					return "";
				}
			}
		}
		catch (WebException ex)
		{
			throw new TranslatorException("can't reach " + service + " (" + ex.Status + ")");
		}
	}

	private static string Read(HttpWebResponse response)
	{
		using StreamReader reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8);
		return reader.ReadToEnd();
	}
}
