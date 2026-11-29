using System;
using System.Net;
using Newtonsoft.Json.Linq;

namespace IsaClient.Community;

/// <summary>
/// The free MyMemory translation service (api.mymemory.translated.net). The quota belongs to
/// <see cref="TranslatorAccounts.Email"/>, which changes by itself when it runs out.
/// </summary>
internal sealed class MyMemoryTranslator : ITranslationEngine
{
	private const string Endpoint = "https://api.mymemory.translated.net/get";

	public string Name => "MyMemory";

	/// <summary>MyMemory takes up to 500 bytes of text per request.</summary>
	public int MaxBytes => 480;

	public string Request(string text, ChatLanguage from, ChatLanguage to)
	{
		for (int attempt = 0; attempt < 6; attempt++)
		{
			JObject reply = Call(text, from.ServiceCode + "|" + to.ServiceCode, TranslatorAccounts.Email);
			string status = reply["responseStatus"]?.ToString() ?? "";
			string translated = (string)reply["responseData"]?["translatedText"] ?? "";
			string details = reply["responseDetails"]?.ToString() ?? "";
			bool quota = status == "429" || (bool?)reply["quotaFinished"] == true || translated.StartsWith("MYMEMORY WARNING", StringComparison.OrdinalIgnoreCase);
			if (quota || details.IndexOf("EMAIL", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				if (!TranslatorAccounts.Rotate())
				{
					throw new TranslatorException("the free daily translations of MyMemory ran out, try again tomorrow");
				}
				continue;
			}
			if (details.IndexOf("DISTINCT LANGUAGES", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				return text;
			}
			if (status != "200")
			{
				throw new TranslatorException(string.IsNullOrEmpty(details) ? ("MyMemory error " + status) : details.ToLowerInvariant());
			}
			return WebUtility.HtmlDecode(translated);
		}
		throw new TranslatorException("MyMemory keeps refusing, try again later");
	}

	private JObject Call(string text, string pair, string email)
	{
		string url = Endpoint + "?q=" + Uri.EscapeDataString(text) + "&langpair=" + Uri.EscapeDataString(pair) + "&de=" + Uri.EscapeDataString(email);
		string body = TranslatorWeb.Get(url, Name, out int status);
		try
		{
			return JObject.Parse(body);
		}
		catch (Exception) when (status != 200)
		{
			throw new TranslatorException("MyMemory error " + status);
		}
	}
}
