using Godot;

namespace Zinder.Game;

/// <summary>Shared colors and small builders for code-constructed UI.</summary>
public static class UiKit
{
    public static readonly Color Ink = new(0.96f, 0.93f, 0.9f);
    public static readonly Color InkDim = new(0.8f, 0.73f, 0.76f);
    public static readonly Color Dark = new(0.12f, 0.08f, 0.11f);
    public static readonly Color Panel = new(0.17f, 0.11f, 0.15f, 0.92f);    // plum, lets the room show through a little
    public static readonly Color PanelLight = new(0.27f, 0.18f, 0.24f, 0.98f);
    public static readonly Color Frame = new(0.78f, 0.62f, 0.7f);            // dusty rose borders
    public static readonly Color Accent = new(0.9f, 0.52f, 0.68f);           // romance pink
    public static readonly Color Good = new(0.5f, 0.86f, 0.55f);
    public static readonly Color Bad = new(0.95f, 0.38f, 0.35f);
    public static readonly Color Gold = new(0.98f, 0.83f, 0.45f);
    public static readonly Color Chaos = new(1f, 0.58f, 0.25f);

    // Phone screen (cream paper) and the darker inks that stay readable on it.
    public static readonly Color Cream = new(0.95f, 0.91f, 0.84f);
    public static readonly Color PhoneInk = new(0.22f, 0.13f, 0.19f);
    public static readonly Color PhoneDim = new(0.47f, 0.37f, 0.43f);
    public static readonly Color Wine = new(0.6f, 0.15f, 0.32f);
    public static readonly Color GoodDark = new(0.16f, 0.5f, 0.27f);
    public static readonly Color BadDark = new(0.75f, 0.14f, 0.16f);
    public static readonly Color ChaosDark = new(0.78f, 0.36f, 0.04f);

    /// <summary>v8.5: the ink green of the staff-room floor (staff_room.png); fills the portrait frames and the L3 file.</summary>
    public static readonly Color LoungeGreen = new(0f, 0.188f, 0.157f);   // #003028
    /// <summary>v8.5: tutorial highlight text colour (same lime as the dialog key hints).</summary>
    public static readonly Color Highlight = new(0.831f, 0.929f, 0.2f);   // #D4ED33
    /// <summary>Grey for frames of levels not reached yet.</summary>
    public static readonly Color Locked = new(0.5f, 0.5f, 0.52f);

    /// <summary>Name plate color per speaker, so players can tell who is talking at a glance. All keep white bold text
    /// readable (contrast ≥ 5:1); the name itself stays the primary cue (GDD III.C).</summary>
    public static Color SpeakerColor(string speaker) => speaker switch
    {
        "player" => new Color(0.24f, 0.33f, 0.55f),     // slate blue
        "zombella" => new Color(0.55f, 0.2f, 0.6f),     // violet
        "calla" => new Color(0.08f, 0.45f, 0.45f),      // teal
        "mortimer" => new Color(0.52f, 0.33f, 0.12f),   // bronze
        "edgar" => new Color(0.2f, 0.42f, 0.22f),       // forest green
        "maggie" => new Color(0.72f, 0.3f, 0.08f),      // burnt orange
        _ => Wine,                                      // morta and anyone else
    };

    public static StyleBoxFlat SpeakerPlate(string speaker, int pad) => Box(SpeakerColor(speaker), 14, Frame, 2, pad);

    public static GameRoot G => GameRoot.I;

    public static StyleBoxFlat Box(Color bg, int radius = 18, Color? border = null, int borderW = 0, int pad = 16)
    {
        var s = new StyleBoxFlat { BgColor = bg };
        s.SetCornerRadiusAll(radius);
        if (border.HasValue) { s.BorderColor = border.Value; s.SetBorderWidthAll(borderW); }
        s.ContentMarginLeft = s.ContentMarginRight = pad;
        s.ContentMarginTop = s.ContentMarginBottom = pad * 0.6f;
        return s;
    }

    public static void StyleTheme(Theme t, Font bold)
    {
        t.SetStylebox("normal", "Button", Box(new Color(0.3f, 0.18f, 0.26f), 14, Frame, 2));
        t.SetStylebox("hover", "Button", Box(new Color(0.42f, 0.25f, 0.35f), 14, Accent, 3));
        t.SetStylebox("pressed", "Button", Box(new Color(0.55f, 0.2f, 0.36f), 14, Accent, 3));
        t.SetStylebox("disabled", "Button", Box(new Color(0.2f, 0.18f, 0.22f), 14, new Color(0.3f, 0.28f, 0.32f), 2));
        t.SetStylebox("focus", "Button", Box(new Color(0, 0, 0, 0), 14, Gold, 3));
        // CDD V5.2: torn-tape buttons (button 1 = normal, button 2 = hover / pressed), 9-sliced so any size keeps
        // the tape edges; a disabled button is the normal tape greyed out. Hover is the "glow" state (III.C1).
        var tape = V52.Tex("ui/button.png");
        var tapeHover = V52.Tex("ui/button_hover.png");
        if (tape != null && tapeHover != null)
        {
            StyleBoxTexture Tape(Texture2D tex, Color mod) => new()
            {
                Texture = tex, ModulateColor = mod,
                TextureMarginLeft = 70, TextureMarginRight = 70, TextureMarginTop = 40, TextureMarginBottom = 50,
                ContentMarginLeft = 34, ContentMarginRight = 44, ContentMarginTop = 6, ContentMarginBottom = 16,
            };
            t.SetStylebox("normal", "Button", Tape(tape, Colors.White));
            t.SetStylebox("hover", "Button", Tape(tapeHover, Colors.White));
            t.SetStylebox("pressed", "Button", Tape(tapeHover, new Color(0.85f, 0.85f, 0.85f)));
            t.SetStylebox("disabled", "Button", Tape(tape, new Color(0.45f, 0.42f, 0.48f, 0.8f)));
            t.SetStylebox("focus", "Button", new StyleBoxEmpty());
            t.SetColor("font_hover_color", "Button", new Color(1f, 1f, 0.85f));
            t.SetColor("font_outline_color", "Button", new Color(0.08f, 0.04f, 0.1f));
            t.SetConstant("outline_size", "Button", 6);
        }
        t.SetFont("font", "Button", bold);
        t.SetColor("font_color", "Button", Ink);
        t.SetColor("font_disabled_color", "Button", new Color(0.55f, 0.52f, 0.55f));
        t.SetColor("font_color", "Label", Ink);
        t.SetStylebox("panel", "PanelContainer", Box(new Color(Panel, 0.97f), 22, Frame, 3, 28));
        t.SetStylebox("panel", "Panel", Box(Panel, 22, Frame, 3));
    }

    public static Label Label(string text, int size = 28, Color? color = null, HorizontalAlignment align = HorizontalAlignment.Left, bool bold = false)
    {
        var l = new Label { Text = text, HorizontalAlignment = align, VerticalAlignment = VerticalAlignment.Center };
        l.AddThemeFontSizeOverride("font_size", size);
        if (color.HasValue) l.AddThemeColorOverride("font_color", color.Value);
        if (bold) l.AddThemeFontOverride("font", G.Theme.GetFont("bold", "Fonts"));
        l.MouseFilter = Control.MouseFilterEnum.Ignore;
        return l;
    }

    public static Label Wrapped(string text, int size, Color? color = null, HorizontalAlignment align = HorizontalAlignment.Left)
    {
        var l = Label(text, size, color, align);
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        return l;
    }

    public static Button Button(string text, Action onPressed, int size = 30, Vector2? minSize = null)
    {
        var b = new Button { Text = text, CustomMinimumSize = minSize ?? new Vector2(300, 66), FocusMode = Control.FocusModeEnum.None };
        b.AddThemeFontSizeOverride("font_size", size);
        b.Pressed += () =>
        {
            G.Sfx.Play(SfxEvent.Button);
            onPressed();
        };
        return b;
    }

    public static T Place<T>(T c, float x, float y, float w, float h) where T : Control
    {
        c.Position = new Vector2(x, y);
        c.Size = new Vector2(w, h);
        return c;
    }

    /// <summary>Full-rect control that blocks clicks to whatever is beneath.</summary>
    public static Control Blocker(Color? dim = null)
    {
        var c = new ColorRect { Color = dim ?? new Color(0, 0, 0, 0.55f), MouseFilter = Control.MouseFilterEnum.Stop };
        return Place(c, 0, 0, 1920, 1080);
    }

    static readonly Dictionary<Texture2D, Texture2D> TrimCache = new();

    /// <summary>The texture cropped to its visible (non-transparent) area, so icons line up with text. Cached.</summary>
    public static Texture2D? Trimmed(Texture2D? tex)
    {
        if (tex == null) return null;
        if (TrimCache.TryGetValue(tex, out var t)) return t;
        var used = tex.GetImage()?.GetUsedRect() ?? new Rect2I(0, 0, tex.GetWidth(), tex.GetHeight());
        t = used.Size.X > 0 && used.Size.Y > 0 ? new AtlasTexture { Atlas = tex, Region = new Rect2(used.Position, used.Size) } : tex;
        TrimCache[tex] = t;
        return t;
    }

    /// <summary>v8.5 Flesh icon (MAIN GAMEPLAY/flesh.PNG), trimmed.</summary>
    public static Texture2D? FleshIcon => Trimmed(Art.Ui("flesh.png"));

    /// <summary>A text label followed by an icon at the text's height (results stats, Flesh amounts, HUD).</summary>
    public static HBoxContainer IconText(string text, Texture2D? icon, int size, Color color, bool bold = false, float iconScale = 1.15f)
    {
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", Math.Max(4, size / 5));
        var l = Label(text, size, color, HorizontalAlignment.Left, bold);
        l.ClipText = false;
        row.AddChild(l);
        if (icon != null)
        {
            float h = size * iconScale, w = h * icon.GetWidth() / Mathf.Max(1, icon.GetHeight());
            row.AddChild(new TextureRect
            {
                Texture = icon, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                CustomMinimumSize = new Vector2(w, h), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore,
            });
        }
        return row;
    }

    public static async Task Wait(Node n, double seconds)
    {
        await n.ToSignal(n.GetTree().CreateTimer(seconds, processAlways: false), SceneTreeTimer.SignalName.Timeout);
    }
}
