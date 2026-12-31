using System;
using System.Collections.Generic;
using Godot;

namespace AirportGame;

public enum Sound { Tap, Tick, Place, Refuse, Drop }

/// <summary>Small sounds for building and buttons. They are worked out here from sine waves, so there are no sound files.</summary>
public partial class Sounds : Node
{
    const int Rate = 44100; const string Setting = "user://sound-off.txt";
    static Sounds? here; static bool? off; static ulong lastTick; readonly Dictionary<Sound, AudioStreamWav> all = []; readonly AudioStreamPlayer[] players = new AudioStreamPlayer[8]; int next;

    public static bool Off
    {
        get => off ??= FileAccess.FileExists(Setting);
        set { off = value; if (value) { using var f = FileAccess.Open(Setting, FileAccess.ModeFlags.Write); f?.StoreString("Sounds are off."); } else if (FileAccess.FileExists(Setting)) DirAccess.RemoveAbsolute(Setting); }
    }
    public static CheckBox Switch() { var c = new CheckBox { Text = "Building and button sounds", ButtonPressed = !Off, FocusMode = Control.FocusModeEnum.None }; c.Toggled += on => Off = !on; return c; }

    public override void _Ready()
    {
        here = this; for (int i = 0; i < players.Length; i++) AddChild(players[i] = new());
        // start pitch, end pitch, seconds, how fast it dies, loudness
        all[Sound.Tap] = Make(0.05f, (900, 700, 90, 0.5f)); all[Sound.Tick] = Make(0.05f, (1250, 1180, 110, 0.6f), (2500, 2400, 190, 0.18f)); all[Sound.Place] = Make(0.32f, (210, 105, 15, 0.9f), (640, 640, 26, 0.28f), (960, 960, 20, 0.22f));
        all[Sound.Refuse] = Make(0.22f, (196, 150, 17, 0.7f), (185, 141, 17, 0.4f)); all[Sound.Drop] = Make(0.12f, (520, 260, 32, 0.45f));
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
        if (here is null || Off) return; var p = here.players[here.next++ % here.players.Length]; p.Stream = here.all[s]; p.PitchScale = pitch; p.VolumeDb = -quieter - (s switch { Sound.Tap => 24, Sound.Tick => 20, Sound.Place => 11, _ => 14 }); p.Play();
    }
    /// <summary>One more tile, or one fewer: a tick that climbs as the area grows.</summary>
    public static void Tick(int size) { ulong now = Time.GetTicksMsec(); if (now - lastTick < 28) return; lastTick = now; Play(Sound.Tick, 0.8f + 0.7f * (1 - MathF.Exp(-size / 26f))); }
}
