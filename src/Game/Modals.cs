using Godot;

namespace Zinder.Game;

/// <summary>Centered modal panels (confirm, menus, scoreboard) layered over the current scene.</summary>
public static class Modals
{
    static GameRoot G => GameRoot.I;

    public sealed class Handle
    {
        public required Control Root;
        public required VBoxContainer Box;
        public void Close() => Root.QueueFree();
    }

    /// <summary>Default info-box width: wider than the whole phone, so a box over gameplay never shares space with it.</summary>
    public const float DefaultWidth = 1240;

    private static readonly List<Control> Live = new();

    /// <summary>The topmost open modal (keyboard shortcuts only go to it).</summary>
    public static Control? Top => Live.Count > 0 ? Live[^1] : null;

    /// <summary>True while any modal is on screen (gameplay hides its direction buttons meanwhile).</summary>
    public static bool AnyOpen => Live.Count > 0;

    public static Handle Open(Control parent, string title, float width = DefaultWidth)
    {
        // Explicit 1920x1080 rects (all hosts are base-resolution roots). Anchors + size would double the offsets.
        var root = UiKit.Place(new Control { MouseFilter = Control.MouseFilterEnum.Stop }, 0, 0, 1920, 1080);
        Live.Add(root);
        root.TreeExiting += () => Live.Remove(root);
        root.AddChild(UiKit.Place(UiKit.Blocker(), 0, 0, 1920, 1080));
        var center = UiKit.Place(new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore }, 0, 0, 1920, 1080);
        root.AddChild(center);
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(width, 0) };
        center.AddChild(panel);
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 16);
        panel.AddChild(box);
        if (title != "") box.AddChild(UiKit.Label(title, 44, UiKit.Gold, HorizontalAlignment.Center, bold: true));
        parent.AddChild(root);
        return new Handle { Root = root, Box = box };
    }

    public static Task<int> Choice(Control parent, string title, string body, params string[] buttons)
    {
        var tcs = new TaskCompletionSource<int>();
        var h = Open(parent, title);
        if (body != "")
        {
            var text = UiKit.Wrapped(body, 30, UiKit.Ink, HorizontalAlignment.Center);
            text.CustomMinimumSize = new Vector2(DefaultWidth - 80, 0);
            h.Box.AddChild(text);
        }
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 24);
        h.Box.AddChild(row);
        for (int i = 0; i < buttons.Length; i++)
        {
            int idx = i;
            row.AddChild(UiKit.Button(buttons[i], () => { h.Close(); tcs.TrySetResult(idx); }, 30, new Vector2(260, 70)));
        }
        // Keyboard: Enter picks the first button; Esc the last one (when there are two or more).
        ModalKeys.Attach(h.Root, k =>
        {
            if (k is Key.Enter or Key.KpEnter) { h.Close(); tcs.TrySetResult(0); }
            else if (k == Key.Escape && buttons.Length > 1) { h.Close(); tcs.TrySetResult(buttons.Length - 1); }
        });
        return tcs.Task;
    }

    public static async Task<bool> Confirm(Control parent, string body) =>
        await Choice(parent, "", body, G.T("common.yes"), G.T("common.no")) == 0;

    public static Task<int> Menu(Control parent, string title, IList<(string text, bool enabled)> items)
    {
        var tcs = new TaskCompletionSource<int>();
        var h = Open(parent, title, 760);
        for (int i = 0; i < items.Count; i++)
        {
            int idx = i;
            var b = UiKit.Button(items[i].text, () => { h.Close(); tcs.TrySetResult(idx); }, 30, new Vector2(660, 72));
            b.Disabled = !items[i].enabled;
            h.Box.AddChild(b);
        }
        // Keyboard: Enter / Esc pick the first item (Resume in the pause menu).
        ModalKeys.Attach(h.Root, k =>
        {
            if (k is Key.Enter or Key.KpEnter or Key.Escape) { h.Close(); tcs.TrySetResult(0); }
        });
        return tcs.Task;
    }

    /// <summary>Settings (GDD III.F): language, sound, reduced motion, archiving 5 s / assisted 8 s, reset progress.</summary>
    public static async Task Settings(Control parent, bool allowReset, Action? onReset = null)
    {
        while (true)
        {
            var tcs = new TaskCompletionSource<string>();
            var h = Open(parent, G.T("settings.title"), 1100);
            var s = G.Save.Settings;

            HBoxContainer Row(string label)
            {
                var row = new HBoxContainer();
                row.AddThemeConstantOverride("separation", 16);
                var l = UiKit.Label(label, 30);
                l.CustomMinimumSize = new Vector2(400, 0);
                row.AddChild(l);
                h.Box.AddChild(row);
                return row;
            }
            void Opt(HBoxContainer row, string text, bool selected, string action)
            {
                var b = UiKit.Button((selected ? "● " : "○ ") + text, () => { h.Close(); tcs.TrySetResult(action); }, 26, new Vector2(300, 60));
                if (selected) b.AddThemeColorOverride("font_color", UiKit.Gold);
                row.AddChild(b);
            }

            var lang = Row(G.T("settings.language"));
            Opt(lang, "English", s.Language == "en", "lang_en");
            Opt(lang, "中文", s.Language == "zh", "lang_zh");
            var snd = Row(G.T("settings.sound"));
            Opt(snd, G.T("common.on"), s.Sound, "sound_on");
            Opt(snd, G.T("common.off"), !s.Sound, "sound_off");
            var rm = Row(G.T("settings.reduce_motion"));
            Opt(rm, G.T("common.on"), s.ReduceMotion, "rm_on");
            Opt(rm, G.T("common.off"), !s.ReduceMotion, "rm_off");
            var ca = Row(G.T("settings.archive"));
            Opt(ca, G.T("settings.archive_standard"), !s.AssistArchive, "assist_off");
            Opt(ca, G.T("settings.archive_assist"), s.AssistArchive, "assist_on");

            var bottom = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
            bottom.AddThemeConstantOverride("separation", 30);
            h.Box.AddChild(bottom);
            if (allowReset)
            {
                var reset = UiKit.Button(G.T("settings.reset"), () => { h.Close(); tcs.TrySetResult("reset"); }, 28, new Vector2(340, 66));
                reset.AddThemeColorOverride("font_color", UiKit.Bad);
                bottom.AddChild(reset);
            }
            bottom.AddChild(UiKit.Button(G.T("settings.close"), () => { h.Close(); tcs.TrySetResult("close"); }, 28, new Vector2(340, 66)));

            var action = await tcs.Task;
            switch (action)
            {
                case "lang_en": G.SetLanguage("en"); break;
                case "lang_zh": G.SetLanguage("zh"); break;
                case "sound_on": G.SetSound(true); break;
                case "sound_off": G.SetSound(false); break;
                case "rm_on": s.ReduceMotion = true; G.Persist(); break;
                case "rm_off": s.ReduceMotion = false; G.Persist(); break;
                case "assist_on": s.AssistArchive = true; G.Persist(); break;
                case "assist_off": s.AssistArchive = false; G.Persist(); break;
                case "reset":
                    if (await Confirm(parent, G.T("settings.reset_confirm")))
                    {
                        G.ResetProgress();
                        onReset?.Invoke();
                        return;
                    }
                    break;
                default: return;
            }
        }
    }

    /// <summary>One-button info box; Enter also closes it (keyboard friendly).</summary>
    public static Task Info(Control parent, string title, string body, string button) => Choice(parent, title, body, button);
}

/// <summary>Keyboard shortcuts for a modal; only the topmost modal receives them. Consumes the key.</summary>
public partial class ModalKeys : Node
{
    private Control _root = null!;
    private Action<Key> _onKey = null!;
    private ulong _openedAt;

    public static void Attach(Control root, Action<Key> onKey) =>
        root.AddChild(new ModalKeys { _root = root, _onKey = onKey, _openedAt = Time.GetTicksMsec() });

    public override void _Input(InputEvent ev)
    {
        if (ev is not InputEventKey { Pressed: true, Echo: false } k) return;
        if (Modals.Top != _root || Time.GetTicksMsec() - _openedAt < 120) return;   // the key that opened it must not close it
        if (k.Keycode is Key.Enter or Key.KpEnter or Key.Escape)
        {
            GetViewport()?.SetInputAsHandled();
            _onKey(k.Keycode);
        }
    }
}
