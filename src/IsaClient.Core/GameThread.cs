using System;
using System.Threading;
using Terraria;

namespace IsaClient.Core;

/// <summary>
/// Where the code after an <c>await</c> started on the game's thread continues: the game's own queue, run every update.
/// Windows Forms puts its own in otherwise, tied to a hidden window, and an await that ends when that window is not there
/// (closing, a device change) takes the whole game down from a background thread.
/// </summary>
public sealed class GameThread : SynchronizationContext
{
	private readonly int _thread = Thread.CurrentThread.ManagedThreadId;

	public static void Install()
	{
		SetSynchronizationContext(new GameThread());
	}

	public override SynchronizationContext CreateCopy()
	{
		return this;
	}

	public override void Post(SendOrPostCallback d, object state)
	{
		Main.QueueMainThreadAction(delegate
		{
			Run(d, state);
		});
	}

	public override void Send(SendOrPostCallback d, object state)
	{
		if (Thread.CurrentThread.ManagedThreadId == _thread)
		{
			d(state);
			return;
		}
		using ManualResetEventSlim done = new ManualResetEventSlim();
		Main.QueueMainThreadAction(delegate
		{
			Run(d, state);
			done.Set();
		});
		done.Wait();
	}

	private static void Run(SendOrPostCallback d, object state)
	{
		try
		{
			d(state);
		}
		catch (Exception ex)
		{
			ClientLog.LogException(ex);
		}
	}
}
