using Godot;
using Zinder.Core;

namespace Zinder.Game;

/// <summary>
/// Story dialogue (GDD II.N): one line at a time, speaker centered, name plate + box below. Mouse click, Enter or
/// Space advances; Skip ends the whole sequence. No gameplay timers run here. The key / click that advances the last
/// line is swallowed so it never leaks into gameplay.
/// </summary>
public partial class DialogueOverlay : Control
{
    static GameRoot G => GameRoot.I;
    static readonly HashSet<string> Portraits = new() { "morta", "zombella", "calla", "mortimer", "edgar", "maggie" };

    private NpcView _npc = null!;
    private PanelContainer _nameplate = null!;
    private Label _name = null!, _text = null!, _advance = null!;
    private Button _skip = null!;
    private ColorRect _dim = null!;

    private TaskCompletionSource<bool>? _advanceTcs;   // true = skip
    private ulong _shownAt;

    /// <summary>Stage cues embedded in story lines ("props", "knock", "sign").</summary>
    public Action<string>? OnCue;
    /// <summary>The line currently shown (dev harness / tests).</summary>
    public StoryLine? Current { get; private set; }
    public bool Active => _advanceTcs != null;

    public override void _Ready()
    {
        Size = new Vector2(1920, 1080);
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        _dim = new ColorRect { Color = new Color(0, 0, 0, 0.3f), MouseFilter = MouseFilterEnum.Ignore };
        UiKit.Place(_dim, 0, 0, 1920, 1080);
        AddChild(_dim);

        _npc = new NpcView { Framed = true, ShowName = false };
        UiKit.Place(_npc, 660, 110, 600, 690);
        AddChild(_npc);

        var box = new Panel { MouseFilter = MouseFilterEnum.Ignore };
        box.AddThemeStyleboxOverride("panel", UiKit.Box(new Color(UiKit.Panel, 0.97f), 24, UiKit.Frame, 3));
        UiKit.Place(box, 160, 800, 1600, 250);
        AddChild(box);
        _text = UiKit.Wrapped("", 38, UiKit.Ink);
        UiKit.Place(_text, 200, 832, 1520, 170);
        _text.VerticalAlignment = VerticalAlignment.Top;
        AddChild(_text);
        _advance = UiKit.Label("", 22, UiKit.InkDim, HorizontalAlignment.Right);
        UiKit.Place(_advance, 1100, 1004, 630, 36);
        AddChild(_advance);

        _nameplate = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        _nameplate.AddThemeStyleboxOverride("panel", UiKit.Box(UiKit.Wine, 14, UiKit.Frame, 2, 22));
        UiKit.Place(_nameplate, 190, 752, 360, 64);
        _name = UiKit.Label("", 32, Colors.White, HorizontalAlignment.Left, bold: true);
        _nameplate.AddChild(_name);
        AddChild(_nameplate);

        _skip = UiKit.Button("", () => _advanceTcs?.TrySetResult(true), 28, new Vector2(200, 64));
        UiKit.Place(_skip, 1690, 24, 200, 64);
        AddChild(_skip);
    }

    public override void _GuiInput(InputEvent ev)
    {
        if (ev is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }) TryAdvance();
    }

    public override void _Input(InputEvent ev)
    {
        if (!Visible || Modals.AnyOpen) return;
        if (ev is InputEventKey { Echo: false } k && (k.Keycode is Key.Enter or Key.KpEnter or Key.Space))
        {
            GetViewport()?.SetInputAsHandled();   // never leaks into gameplay (press or release)
            if (k.Pressed) TryAdvance();
        }
        else if (ev is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } && _skip.Visible)
        {
            GetViewport()?.SetInputAsHandled();
            _advanceTcs?.TrySetResult(true);
        }
    }

    private void TryAdvance()
    {
        if (_advanceTcs == null) return;
        if (Time.GetTicksMsec() - _shownAt < 150) return;   // swallow the input that opened the line
        G.Sfx.Play(SfxEvent.DialogueAdvance);
        _advanceTcs.TrySetResult(false);
    }

    /// <summary>Plays a story sequence. Returns true if the player skipped it. Cues still fire on skip
    /// (the result of skipping equals completing, GDD II.N).</summary>
    public async Task<bool> Play(string seqId, bool allowSkip = true)
    {
        var lines = G.Story.Get(seqId);
        Visible = true;
        _skip.Visible = allowSkip;
        _skip.Text = G.T("dialog.skip");
        _advance.Text = "▼ " + G.T("dialog.advance");
        var firstNpc = lines.FirstOrDefault(l => Portraits.Contains(l.Speaker))?.Speaker;
        if (firstNpc != null) _npc.Npc = firstNpc;
        bool skipped = false;
        int i = 0;
        for (; i < lines.Count; i++)
        {
            var line = lines[i];
            if (line.Cue != null) OnCue?.Invoke(line.Cue);
            Show(line);
            _advanceTcs = new TaskCompletionSource<bool>();
            if (await _advanceTcs.Task) { skipped = true; break; }
        }
        for (i++; skipped && i < lines.Count; i++)
            if (lines[i].Cue != null) OnCue?.Invoke(lines[i].Cue!);
        _advanceTcs = null;
        Current = null;
        Visible = false;
        return skipped;
    }

    private void Show(StoryLine line)
    {
        Current = line;
        _shownAt = Time.GetTicksMsec();
        if (Portraits.Contains(line.Speaker))
        {
            _npc.Mood = MoodFor(line.Id);
            _npc.Npc = line.Speaker;
        }
        string name = line.IsAction ? "" : G.T("speaker." + line.Speaker);
        _nameplate.Visible = name != "";
        _name.Text = name;
        _nameplate.AddThemeStyleboxOverride("panel", UiKit.SpeakerPlate(line.Speaker, 22));
        _text.Text = line.IsAction ? "— " + line.Text(G.Lang) + " —" : line.Text(G.Lang);
        _text.AddThemeColorOverride("font_color", line.IsAction ? UiKit.InkDim : UiKit.Ink);
        _text.HorizontalAlignment = line.IsAction ? HorizontalAlignment.Center : HorizontalAlignment.Left;
    }

    private static string MoodFor(string id) =>
        id is "L1WIN01" or "L1WIN03" ? "cry" :
        id.Contains("FAIL") ? "sad" :
        id.Contains("WIN") || id.StartsWith("END") || id.StartsWith("JOIN") ? "happy" : "neutral";

    public void DevAdvance() => _advanceTcs?.TrySetResult(false);
    public void DevSkip() => _advanceTcs?.TrySetResult(true);
}
