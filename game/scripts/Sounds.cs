using System;
using System.Collections.Generic;
using Godot;

namespace AirportGame;

public enum Sound { Tap, Tick, Place, Refuse, Drop, Request }

/// <summary>Small sounds for building and buttons. They are worked out here from sine waves, so there are no sound files.</summary>
public partial class Sounds : Node
{
    const int Rate = 44100;
    static Sounds? here; static ulong lastTick; readonly Dictionary<Sound, AudioStreamWav> all = []; readonly AudioStreamPlayer[] players = new AudioStreamPlayer[8]; int next;

    public override void _Ready()
    {
        here = this; Volumes.Setup(); for (int i = 0; i < players.Length; i++) AddChild(players[i] = new() { Bus = Volumes.Bus(Channel.Buttons) });
        // start pitch, end pitch, seconds, how fast it dies, loudness
        all[Sound.Tap] = Make(0.05f, (900, 700, 90, 0.5f)); all[Sound.Tick] = Make(0.05f, (1250, 1180, 110, 0.6f), (2500, 2400, 190, 0.18f)); all[Sound.Place] = Make(0.32f, (210, 105, 15, 0.9f), (640, 640, 26, 0.28f), (960, 960, 20, 0.22f));
        all[Sound.Refuse] = Make(0.22f, (196, 150, 17, 0.7f), (185, 141, 17, 0.4f)); all[Sound.Drop] = Make(0.12f, (520, 260, 32, 0.45f));
        all[Sound.Request] = Make(0.14f, (330, 700, 38, 0.8f), (660, 1400, 60, 0.12f));      // a bubble that pops: a quick, round note going up
    }
    public override void _ExitTree() { if (here == this) here = null; }

    static AudioStreamWav Make(float length, params (float from, float to, float die, float loud)[] parts)
    {
        int n = (int)(length * Rate); var data = new byte[n * 2]; Span<double> phase = stackalloc double[parts.Length];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate, k = i / (float)n, v = 0; for (int p = 0; p < parts.Length; p++) { var (a, b, die, loud) = parts[p]; phase[p] += Math.Tau * Mathf.Lerp(a, b, MathF.Sqrt(k)) / Rate; v += (float)Math.Sin(phase[p]) * loud * MathF.Exp(-t * die); }
            v *= MathF.Min(1, t / 0.002f) * MathF.Min(1, (1 - k) * 12); short s = (short)(Math.Clamp(v * 0.6f, -1, 1) * short.MaxValue); data[i * 2] = (byte)s; data[i * 2 + 1] = (byte)(s >> 8);
        }
        return new() { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Rate, Data = data };
    }

    public static void Play(Sound s, float pitch = 1, float quieter = 0)
    {
        if (here is null) return; var p = here.players[here.next++ % here.players.Length]; p.Stream = here.all[s]; p.PitchScale = pitch; p.VolumeDb = -quieter - (s switch { Sound.Tap => 24, Sound.Tick => 20, Sound.Place => 11, Sound.Request => 17, _ => 14 }); p.Play();
    }
    static ulong lastPop;
    /// <summary>Whether a new request makes a small pop. Changing it saves it, and turning it on plays one.</summary>
    public static bool RequestPop { get => Volumes.RequestPop; set { if (Volumes.RequestPop == value) return; Volumes.RequestPop = value; Volumes.Save(); if (value) Play(Sound.Request); } }
    /// <summary>Somebody asks for something. In a fast game, requests that come close together share one pop.</summary>
    public static void Request() { ulong now = Time.GetTicksMsec(); if (!RequestPop || lastPop != 0 && now - lastPop < 700) return; lastPop = now; Play(Sound.Request); }

    /// <summary>One more tile, or one fewer: a tick that climbs as the area grows.</summary>
    public static void Tick(int size) { ulong now = Time.GetTicksMsec(); if (now - lastTick < 28) return; lastTick = now; Play(Sound.Tick, 0.8f + 0.7f * (1 - MathF.Exp(-size / 26f))); }
}
