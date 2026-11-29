using System;
using System.Collections.Generic;
using System.Text;
using IsaClient.Core;

namespace IsaClient.Community;

/// <summary>Why a translation failed (shown in the chat).</summary>
public sealed class TranslatorException : Exception
{
	public TranslatorException(string message)
		: base(message)
	{
	}
}

public enum TranslationService
{
	Google,
	MyMemory
}

internal interface ITranslationEngine
{
	string Name { get; }

	int MaxBytes { get; }

	string Request(string text, ChatLanguage from, ChatLanguage to);
}

/// <summary>Blocking calls: run them off the game thread.</summary>
public static class Translator
{
	[Setting("TranslatorService")]
	public static TranslationService Service = TranslationService.Google;

	private static readonly ITranslationEngine GoogleEngine = new GoogleTranslator();

	private static readonly ITranslationEngine MyMemoryEngine = new MyMemoryTranslator();

	public static TranslationService Fallback => (Service == TranslationService.Google) ? TranslationService.MyMemory : TranslationService.Google;

	public static string NameOf(TranslationService service)
	{
		return Engine(service).Name;
	}

	public static TranslationService? Find(string text)
	{
		switch ((text ?? "").Trim().ToLowerInvariant())
		{
		case "google":
		case "googletranslate":
		case "gt":
			return TranslationService.Google;
		case "mymemory":
		case "memory":
		case "mm":
			return TranslationService.MyMemory;
		default:
			return null;
		}
	}

	private static ITranslationEngine Engine(TranslationService service)
	{
		return (service == TranslationService.MyMemory) ? MyMemoryEngine : GoogleEngine;
	}

	/// <summary>Translates <paramref name="text"/>; the result keeps its line breaks. Same language in and out = the text as is.</summary>
	public static string Translate(string text, ChatLanguage from, ChatLanguage to)
	{
		if (string.IsNullOrWhiteSpace(text) || from == to)
		{
			return text;
		}
		TranslatorException first;
		try
		{
			return Translate(Engine(Service), text, from, to);
		}
		catch (TranslatorException ex)
		{
			first = ex;
		}
		try
		{
			return Translate(Engine(Fallback), text, from, to);
		}
		catch (TranslatorException)
		{
			throw first;
		}
	}

	private static string Translate(ITranslationEngine engine, string text, ChatLanguage from, ChatLanguage to)
	{
		try
		{
			if (Encoding.UTF8.GetByteCount(text) <= engine.MaxBytes)
			{
				return engine.Request(text, from, to);
			}
			StringBuilder result = new StringBuilder();
			foreach (string chunk in Chunks(text, engine.MaxBytes))
			{
				if (result.Length > 0)
				{
					result.Append(' ');
				}
				result.Append(engine.Request(chunk, from, to));
			}
			return result.ToString();
		}
		catch (TranslatorException)
		{
			throw;
		}
		catch (Exception ex)
		{
			ClientLog.LogException(ex);
			throw new TranslatorException(engine.Name + " sent a reply that could not be read");
		}
	}

	/// <summary>Long text in pieces under the limit, cut between words.</summary>
	private static IEnumerable<string> Chunks(string text, int maxBytes)
	{
		StringBuilder chunk = new StringBuilder();
		foreach (string word in text.Split(' '))
		{
			string piece = word;
			while (Encoding.UTF8.GetByteCount(piece) > maxBytes)
			{
				int cut = Math.Min(piece.Length, maxBytes / 4);
				if (chunk.Length > 0)
				{
					yield return chunk.ToString();
					chunk.Clear();
				}
				yield return piece.Substring(0, cut);
				piece = piece.Substring(cut);
			}
			if (chunk.Length > 0 && Encoding.UTF8.GetByteCount(chunk + " " + piece) > maxBytes)
			{
				yield return chunk.ToString();
				chunk.Clear();
			}
			if (chunk.Length > 0)
			{
				chunk.Append(' ');
			}
			chunk.Append(piece);
		}
		if (chunk.Length > 0)
		{
			yield return chunk.ToString();
		}
	}
}
