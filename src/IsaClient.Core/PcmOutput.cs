using System;
using System.Collections.Generic;
using System.Reflection;
using Microsoft.Xna.Framework.Audio;

namespace IsaClient.Core;

public sealed class PcmOutput : IDisposable
{
	private static readonly FieldInfo HandleField = typeof(SoundEffectInstance).GetField("handle", BindingFlags.Instance | BindingFlags.NonPublic);

	private readonly DynamicSoundEffectInstance _instance;

	private readonly Queue<int> _frames = new Queue<int>();

	private long _submittedFrames;

	private long _playedBase;

	private ulong _samplesAtReset;

	private int _queued;

	public readonly int Channels;

	public readonly int SampleRate;

	public PcmOutput(int sampleRate, int channels)
	{
		Channels = Math.Max(1, Math.Min(2, channels));
		SampleRate = sampleRate;
		_instance = new DynamicSoundEffectInstance(sampleRate, (Channels == 1) ? AudioChannels.Mono : AudioChannels.Stereo);
	}

	public int Queued
	{
		get
		{
			Refresh();
			return _queued;
		}
	}

	public long PlayedFrames
	{
		get
		{
			if (TryState(out ulong samples, out _))
			{
				return (long)(samples - _samplesAtReset);
			}
			return _playedBase;
		}
	}

	public void Submit(short[] samples, int count)
	{
		if (count <= 0)
		{
			return;
		}
		byte[] bytes = new byte[count * 2];
		Buffer.BlockCopy(samples, 0, bytes, 0, bytes.Length);
		_instance.SubmitBuffer(bytes);
		_submittedFrames += count / Channels;
		_queued++;
		if (_instance.State == SoundState.Stopped)
		{
			_instance.Play();
		}
	}

	public void Pause()
	{
		if (_instance.State == SoundState.Playing)
		{
			_instance.Pause();
		}
	}

	public void Resume()
	{
		if (_instance.State == SoundState.Paused)
		{
			_instance.Resume();
		}
	}

	public void Reset()
	{
		_instance.Stop();
		_submittedFrames = 0;
		_playedBase = 0;
		_queued = 0;
		_samplesAtReset = TryState(out ulong samples, out _) ? samples : 0;
	}

	private void Refresh()
	{
		if (TryState(out _, out int buffers))
		{
			_queued = buffers;
		}
		else if (_instance.State != SoundState.Playing)
		{
			_queued = _instance.PendingBufferCount;
		}
	}

	private bool TryState(out ulong samples, out int buffers)
	{
		samples = 0;
		buffers = 0;
		try
		{
			IntPtr handle = (IntPtr)HandleField.GetValue(_instance);
			if (handle == IntPtr.Zero)
			{
				return false;
			}
			FAudio.FAudioSourceVoice_GetState(handle, out FAudio.FAudioVoiceState state, 0u);
			samples = state.SamplesPlayed;
			buffers = (int)state.BuffersQueued;
			return true;
		}
		catch
		{
			return false;
		}
	}

	public void Dispose()
	{
		try
		{
			_instance.Stop();
			_instance.Dispose();
		}
		catch
		{
		}
	}
}
