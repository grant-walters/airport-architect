using Godot;

namespace AirportGame;

/// <summary>
/// Background music: one track for each airport title, made by art/music.py. It keeps its own time, so game speed and pausing don't
/// touch it. A track goes round twice, then there is a quiet stretch. The title screens have no music.
/// How long the quiet lasts and how loud music is against other sounds are guesses.
/// </summary>
public partial class Music : Node
{
    /// <summary>Seconds before the first note in an airport, between two plays, and for fading at the end and between tracks.</summary>
    const float First = 5, Rest = 110, FadeIn = 1.5f, FadeEnd = 6, FadeAway = 2.5f;
    const int Rounds = 2;
    /// <summary>The files are about 20 decibels under full scale. This puts them under a plane, but above the birds.</summary>
    const float Under = -7;

    static Music? here; readonly AudioStreamPlayer player = new() { Bus = Volumes.Bus(Channel.Music) };
    string wanted = "", playing = ""; float level, quiet; double at, length; int round;

    public override void _Ready() { here = this; AddChild(player); }
    public override void _ExitTree() { if (here == this) here = null; player.Stop(); player.Stream = null; }

    /// <summary>The id of the airport title to play for, or nothing for silence. Call it as often as you like.</summary>
    public static void For(string title) { if (here is { } m && m.wanted != title) { m.wanted = title; m.quiet = m.playing.Length > 0 ? 0.5f : First; } }

    /// <summary>Starts now if it is a quiet stretch, so that the volume slider can be judged by ear.</summary>
    public static void Wake() { if (here is { } m) m.quiet = 0; }

    public override void _Process(double delta)
    {
        float dt = Mathf.Min((float)delta, 0.1f);
        if (playing.Length == 0)
        {
            if (wanted.Length == 0 || (quiet -= dt) > 0 || Volumes.Get(Channel.Music) <= 0) return;
            string file = $"res://music/{wanted}.ogg"; if (!ResourceLoader.Exists(file)) { GD.PrintErr($"No music for {wanted}"); quiet = float.PositiveInfinity; return; }
            var track = ResourceLoader.Load<AudioStreamOggVorbis>(file); track.Loop = true; length = track.GetLength(); player.Stream = track; playing = wanted; level = 0; at = 0; round = 0; player.VolumeDb = -80; player.Play();
            return;
        }
        double now = player.GetPlaybackPosition(); if (now < at - length / 2) round++; at = now;
        bool leaving = playing != wanted; double left = (Rounds - round) * length - at;
        level = leaving ? level - dt / FadeAway : Mathf.Min(1, level + dt / FadeIn);
        float end = Mathf.Clamp((float)left / FadeEnd, 0, 1);
        if (level <= 0 || left < 0.1) { player.Stop(); playing = ""; if (!leaving) quiet = Rest; return; }
        player.VolumeDb = Under + Volumes.Db(level * level * end);
    }
}
