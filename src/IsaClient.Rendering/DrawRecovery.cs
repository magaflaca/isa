using System;
using System.Collections;
using System.Diagnostics;
using System.Reflection;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Graphics;
using IsaClient.Core;

namespace IsaClient.Rendering;

public static class DrawRecovery
{
	private const double GiveUpSeconds = 10.0;

	private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

	private static readonly FieldInfo SpriteBatchBegun = typeof(SpriteBatch).GetField("inBeginEndPair", Private) ?? typeof(SpriteBatch).GetField("beginCalled", Private);

	private static readonly FieldInfo SpriteBatchQueued = typeof(SpriteBatch).GetField("spriteQueueCount", Private) ?? typeof(SpriteBatch).GetField("numSprites", Private);

	private static readonly MethodInfo ReleaseTargets = typeof(Main).GetMethod("ReleaseTargets", Private);

	private static readonly string[] TileBatchCounters = { "_queuedSpriteCount", "_batchDataCount", "_batchCount", "_passTextureCount" };

	private static readonly string[] TileBatchLookups = { "_batchLookup", "_textureIdLookup" };

	private static readonly Stopwatch Failing = new Stopwatch();

	private static DateTime _lastLogged = DateTime.MinValue;

	public static bool Recover(Exception ex)
	{
		if (IsFatal(ex) || (ex is OutOfMemoryException && !MemoryGuard.Rescue()))
		{
			return false;
		}
		if (!Failing.IsRunning)
		{
			Failing.Restart();
		}
		else if (Failing.Elapsed.TotalSeconds > GiveUpSeconds)
		{
			return false;
		}
		if (!IsReleasedResource(ex))
		{
			ClientLog.LogOnce(ex);
			GraphicsBackend.NoteFailure(ex);
		}
		else
		{
			GraphicsRebuild.ResourceWasReleased();
		}
		if (IsReleasedResource(ex) && (DateTime.Now - _lastLogged).TotalSeconds > 30.0)
		{
			_lastLogged = DateTime.Now;
			ClientLog.LogException(ex);
		}
		try
		{
			Main.instance.GraphicsDevice.SetRenderTarget(null);
		}
		catch (Exception)
		{
		}
		Close(Main.spriteBatch);
		Close(Main.tileBatch);
		ReleaseGameTargets();
		return true;
	}

	/// <summary>The game's render targets go; it makes them again before the next frame.</summary>
	internal static void ReleaseGameTargets()
	{
		try
		{
			Main.instance.TilePaintSystem?.Reset();
			ReleaseTargets?.Invoke(Main.instance, null);
		}
		catch (Exception)
		{
		}
	}

	public static void UnbindForExit()
	{
		try
		{
			Main.instance?.GraphicsDevice?.SetRenderTarget(null);
		}
		catch (Exception)
		{
		}
	}

	public static void FrameDrawn()
	{
		if (Failing.IsRunning)
		{
			Failing.Reset();
		}
	}

	private static bool IsFatal(Exception ex)
	{
		return ex is StackOverflowException || ex is System.Threading.ThreadAbortException || ex is AccessViolationException;
	}

	private static bool IsReleasedResource(Exception ex)
	{
		for (Exception e = ex; e != null; e = e.InnerException)
		{
			if (e is ObjectDisposedException)
			{
				return true;
			}
		}
		return false;
	}

	private static void Close(SpriteBatch batch)
	{
		if (batch == null || batch.IsDisposed || SpriteBatchBegun == null || SpriteBatchQueued == null)
		{
			return;
		}
		try
		{
			if ((bool)SpriteBatchBegun.GetValue(batch))
			{
				SpriteBatchQueued.SetValue(batch, 0);
				batch.End();
			}
		}
		catch (Exception)
		{
			SpriteBatchBegun.SetValue(batch, false);
		}
	}

	private static void Close(TileBatch batch)
	{
		if (batch == null)
		{
			return;
		}
		try
		{
			foreach (string name in TileBatchCounters)
			{
				typeof(TileBatch).GetField(name, Private)?.SetValue(batch, 0);
			}
			foreach (string name in TileBatchLookups)
			{
				(typeof(TileBatch).GetField(name, Private)?.GetValue(batch) as IDictionary)?.Clear();
			}
			if (typeof(TileBatch).GetField("_batchLookupCache", Private)?.GetValue(batch) is Array cache)
			{
				Array.Clear(cache, 0, cache.Length);
			}
			FieldInfo key = typeof(TileBatch).GetField("_currentBatchKey", Private);
			key?.SetValue(batch, Activator.CreateInstance(key.FieldType));
		}
		catch (Exception)
		{
		}
	}
}
