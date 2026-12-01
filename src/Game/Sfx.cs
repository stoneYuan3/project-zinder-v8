using Godot;

namespace Zinder.Game;

/// <summary>
/// Every audio hook from GDD III.E. Placeholder sounds are short synthesized tones; assign real streams in
/// <see cref="Streams"/> to replace them. The game stays readable with sound off (every event also has a visual).
/// Music hooks (reception / gameplay / ending loops) are silent placeholders.
/// </summary>
public enum SfxEvent
{
    // UI
    Button, DialogueAdvance, Popup,
    // judgment
    Correct, Wrong, CardExit,
    // streak
    StreakStep, StreakTier, StreakReset,
    // answer window
    LastSecond, Timeout,
    // measurement
    MarkerTick, MarkerStop, Mismeasure,
    // archiving
    ArchiveEnter, ArchiveTap, ArchiveSuccess, ArchiveTimeout,
    // chaos
    ChaosStart, ChaosEnd, ChaosBouquet, ChaosHum, ChaosHammer,
    // employees
    EdgarReady, MaggieSave,
    // economy
    FleshGain, Upgrade,
    // story
    Clear, Fail, Interaction, Ending, Knock, Note1, Note2, Note3, Note4,
    Countdown,
    // CDD V5.2 story / UI hooks
    Doorbell, DoorCrash, Wipe, Knuckle, PureTone, TapeMeasure, Cough, Hammer, Stamp, Hum1, Hum2, Bark, Duet,
    SignSlap, StaffSlide, Heartbeat,
}

public partial class Sfx : Node
{
    public bool Enabled { get; set; } = true;

    /// <summary>Art/audio replacement entry point: assign a real AudioStream per event here.</summary>
    public readonly Dictionary<SfxEvent, AudioStream> Streams = new();
    private readonly List<AudioStreamPlayer> _players = new();
    private int _next;

    public override void _Ready()
    {
        for (int i = 0; i < 10; i++)
        {
            var p = new AudioStreamPlayer { VolumeDb = -10 };
            AddChild(p);
            _players.Add(p);
        }
        // (frequency Hz, end frequency for a sweep, duration s)
        Def(SfxEvent.Button, 660, 660, 0.05);
        Def(SfxEvent.DialogueAdvance, 520, 480, 0.04);
        Def(SfxEvent.Popup, 600, 800, 0.08);
        Def(SfxEvent.Correct, 700, 1050, 0.09);
        Def(SfxEvent.Wrong, 220, 150, 0.16);
        Def(SfxEvent.CardExit, 380, 260, 0.06);
        Def(SfxEvent.StreakStep, 660, 760, 0.06);
        Def(SfxEvent.StreakTier, 880, 1320, 0.15);
        Def(SfxEvent.StreakReset, 1400, 200, 0.12);       // "crack"
        Def(SfxEvent.LastSecond, 1000, 1000, 0.03);
        Def(SfxEvent.Timeout, 300, 140, 0.25);
        Def(SfxEvent.MarkerTick, 1200, 1200, 0.012);
        Def(SfxEvent.MarkerStop, 180, 120, 0.08);
        Def(SfxEvent.Mismeasure, 160, 160, 0.3);
        Def(SfxEvent.ArchiveEnter, 600, 1400, 0.35);
        Def(SfxEvent.ArchiveTap, 900, 900, 0.03);
        Def(SfxEvent.ArchiveSuccess, 800, 1600, 0.3);
        Def(SfxEvent.ArchiveTimeout, 400, 120, 0.4);
        Def(SfxEvent.ChaosStart, 300, 500, 0.3);
        Def(SfxEvent.ChaosEnd, 500, 300, 0.2);
        Def(SfxEvent.ChaosBouquet, 900, 300, 0.25);
        Def(SfxEvent.ChaosHum, 330, 350, 0.4);
        Def(SfxEvent.ChaosHammer, 140, 90, 0.07);
        Def(SfxEvent.EdgarReady, 500, 500, 0.1);
        Def(SfxEvent.MaggieSave, 1800, 600, 0.18);
        Def(SfxEvent.FleshGain, 300, 500, 0.07);
        Def(SfxEvent.Upgrade, 523, 1046, 0.4);
        Def(SfxEvent.Clear, 523, 1046, 0.6);
        Def(SfxEvent.Fail, 330, 165, 0.6);
        Def(SfxEvent.Interaction, 700, 900, 0.1);
        Def(SfxEvent.Ending, 392, 784, 0.9);
        Def(SfxEvent.Knock, 120, 100, 0.08);
        Def(SfxEvent.Note1, 523, 523, 0.35);
        Def(SfxEvent.Note2, 659, 659, 0.35);
        Def(SfxEvent.Note3, 784, 784, 0.35);
        Def(SfxEvent.Note4, 1046, 1046, 0.45);
        Def(SfxEvent.Countdown, 440, 440, 0.1);
        Def(SfxEvent.Doorbell, 988, 784, 0.5);
        Def(SfxEvent.DoorCrash, 110, 60, 0.3);
        Def(SfxEvent.Wipe, 2000, 1400, 0.12);
        Def(SfxEvent.Knuckle, 1865, 1865, 0.12);          // B-flat "ting"
        Def(SfxEvent.PureTone, 440, 440, 0.8);
        Def(SfxEvent.TapeMeasure, 1400, 2600, 0.25);
        Def(SfxEvent.Cough, 200, 140, 0.12);
        Def(SfxEvent.Hammer, 160, 90, 0.08);
        Def(SfxEvent.Stamp, 130, 90, 0.12);
        Def(SfxEvent.Hum1, 1175, 1175, 0.45);
        Def(SfxEvent.Hum2, 1318, 1318, 0.55);
        Def(SfxEvent.Bark, 520, 320, 0.15);
        Def(SfxEvent.Duet, 523, 1046, 1.6);
        Def(SfxEvent.SignSlap, 180, 80, 0.15);
        Def(SfxEvent.StaffSlide, 500, 900, 0.18);
        Def(SfxEvent.Heartbeat, 70, 55, 0.12);
    }

    private void Def(SfxEvent e, double f0, double f1, double dur)
    {
        if (!Streams.ContainsKey(e)) Streams[e] = Tone(f0, f1, dur);
    }

    public void Play(SfxEvent e, float pitch = 1f)
    {
        if (!Enabled || !Streams.TryGetValue(e, out var stream)) return;
        var p = _players[_next];
        _next = (_next + 1) % _players.Count;
        p.Stream = stream;
        p.PitchScale = Mathf.Clamp(pitch, 0.25f, 4f);
        p.Play();
    }

    private static AudioStreamWav Tone(double f0, double f1, double dur)
    {
        const int rate = 22050;
        int n = (int)(rate * dur);
        var data = new byte[n * 2];
        double phase = 0;
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / n;
            double f = f0 + (f1 - f0) * t;
            phase += 2 * Math.PI * f / rate;
            double env = Math.Min(1, i / (rate * 0.005)) * (1 - t);
            short s = (short)(Math.Sin(phase) * env * 12000);
            data[i * 2] = (byte)(s & 0xFF);
            data[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
        }
        return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = rate, Stereo = false, Data = data };
    }
}
