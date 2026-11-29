using System;
using System.Text;
using Newtonsoft.Json.Linq;

namespace IsaClient.Community;

internal sealed class GoogleTranslator : ITranslationEngine
{
	private const string Endpoint = "https://translate.googleapis.com/translate_a/single?client=gtx&dt=t";

	public string Name => "Google Translate";

	public int MaxBytes => 600;

	public string Request(string text, ChatLanguage from, ChatLanguage to)
	{
		string url = Endpoint + "&sl=" + Uri.EscapeDataString(Code(from)) + "&tl=" + Uri.EscapeDataString(Code(to)) + "&q=" + Uri.EscapeDataString(text);
		string body = TranslatorWeb.Get(url, Name, out int status);
		if (status == 429)
		{
			throw new TranslatorException("Google Translate is busy, try again in a moment");
		}
		if (status != 200)
		{
			throw new TranslatorException("Google Translate error " + status);
		}
		JArray reply = JArray.Parse(body);
		if (!(reply.Count > 0 && reply[0] is JArray sentences))
		{
			throw new TranslatorException("Google Translate sent no translation");
		}
		StringBuilder result = new StringBuilder();
		foreach (JToken sentence in sentences)
		{
			if (sentence is JArray parts && parts.Count > 0 && parts[0].Type == JTokenType.String)
			{
				result.Append((string)parts[0]);
			}
		}
		return result.ToString();
	}

	private static string Code(ChatLanguage language)
	{
		return (language == ChatLanguages.Auto) ? "auto" : language.ServiceCode;
	}
}
