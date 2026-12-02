using Godot;

namespace Zinder.Game;

/// <summary>
/// The story dialog box (assets/v52/ui/dialog_box.png, 1318 x 480 source px) with the name tab, the line text and the
/// hand continue arrow, at scale <see cref="K"/>. Shared by story dialogue and the tutorials so both look the same.
/// v8.6: when the player speaks the whole box swaps to the player art (ui/dialog_box_player.png, same size and layout,
/// only the colours differ); nothing is tinted in code. The hand wiggles on hover and advances on click.
/// </summary>
public partial class DialogBoxView : Control
{
    static GameRoot G => GameRoot.I;
    public static readonly Vector2 ArtSize = new(1318, 480);

    public float K { get; }
    public Action? OnAdvanceClick;
    public bool PlayerSpeaking { get; private set; }
    private readonly Label _name;
    private readonly RichTextLabel _text;
    private string _line = "", _hint = "";
    private Color _ink = UiKit.Ink;
    static Color HintColor => UiKit.Highlight;
    private readonly Painter _hand;
    private bool _handHover;
    private Texture2D? _tex, _texPlayer;

    Rect2 In(float x, float y, float w, float h) => new(new Vector2(x, y) * K, new Vector2(w, h) * K);

    public DialogBoxView(float k)
    {
        K = k;
        Size = ArtSize * k;
        MouseFilter = MouseFilterEnum.Ignore;
        _tex = V52.Tex("ui/dialog_box.png");
        _texPlayer = V52.Tex("ui/dialog_box_player.png");

        var nameR = In(262, 80, 320, 100);
        _name = UiKit.Label("", (int)(38 * k), Colors.White, HorizontalAlignment.Center, bold: true);
        _name.AddThemeConstantOverride("outline_size", (int)(8 * k));
        _name.AddThemeColorOverride("font_outline_color", new Color(0.1f, 0.04f, 0.1f));
        UiKit.Place(_name, nameR.Position.X, nameR.Position.Y, nameR.Size.X, nameR.Size.Y);
        AddChild(_name);
        var textR = In(270, 228, 900, 165);
        // RichText so a key hint can follow the last word of the line in its own colour (v8.5)
        _text = new RichTextLabel { BbcodeEnabled = true, ScrollActive = false, MouseFilter = MouseFilterEnum.Ignore };
        _text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _text.AddThemeFontSizeOverride("normal_font_size", (int)(36 * k));
        _text.AddThemeFontSizeOverride("bold_font_size", (int)(36 * k));
        _text.AddThemeFontOverride("bold_font", G.Theme.GetFont("bold", "Fonts"));
        UiKit.Place(_text, textR.Position.X, textR.Position.Y, textR.Size.X, textR.Size.Y);
        AddChild(_text);

        var handTex = V52.Tex("ui/hand.png");
        _hand = new Painter
        {
            Paint = p =>
            {
                // hover = a little wiggle (no outline glow)
                float rot = _handHover ? Mathf.Sin(p.Time * 18) * 0.12f : 0;
                float bob = Mathf.Sin(p.Time * 5) * 5 * K;
                p.DrawSetTransform(p.Size / 2 + new Vector2(bob, 0), rot, Vector2.One);
                var r = new Rect2(-p.Size / 2, p.Size);
                if (handTex != null) Art.DrawFit(p, handTex, r);
                else p.DrawString(G.Theme.GetFont("bold", "Fonts"), new Vector2(-p.Size.X / 2, p.Size.Y * 0.25f), "▶", HorizontalAlignment.Center, p.Size.X, (int)(40 * K), UiKit.Accent);
                p.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
            },
            Animated = true, MouseFilter = MouseFilterEnum.Stop, MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        var handR = In(1040, 365, 150, 60);
        UiKit.Place(_hand, handR.Position.X, handR.Position.Y, handR.Size.X, handR.Size.Y);
        _hand.MouseEntered += () => _handHover = true;
        _hand.MouseExited += () => _handHover = false;
        _hand.GuiInput += ev => { if (ev is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }) OnAdvanceClick?.Invoke(); };
        AddChild(_hand);
    }

    public bool ShowHand { get => _hand.Visible; set => _hand.Visible = value; }

    /// <summary>Shows a line. <paramref name="speaker"/> "" = no name tab text; "player" swaps to the player box art.</summary>
    public void Set(string speaker, string text, bool action = false)
    {
        string name = action || speaker == "" ? "" : G.T("speaker." + speaker);
        _name.Text = name;
        _name.Visible = name != "";
        PlayerSpeaking = speaker == "player" && !action;
        _line = text;
        _hint = "";
        _ink = action ? UiKit.InkDim : UiKit.Ink;
        _text.HorizontalAlignment = action ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        Render();
        QueueRedraw();
    }

    /// <summary>What the player should do now (press Enter, a direction key, or wait), shown right after the line.</summary>
    public void SetHint(string? hint)
    {
        bool fresh = (hint ?? "") != "" && hint != _hint;
        _hint = hint ?? "";
        Render();
        // v8.5: highlight text flashes once as it appears (no loop, nothing drawn over the scene)
        if (fresh && !G.ReduceMotion)
        {
            _text.SelfModulate = new Color(1.7f, 1.7f, 1.5f);
            _text.CreateTween().TweenProperty(_text, "self_modulate", Colors.White, 0.35);
        }
    }

    static string Esc(string s) => s.Replace("[", "[lb]");

    private void Render()
    {
        string body = "[color=#" + _ink.ToHtml(false) + "]" + Esc(_line) + "[/color]";
        if (_hint != "") body += "  [color=#" + HintColor.ToHtml(false) + "][b]" + Esc(_hint) + "[/b][/color]";
        _text.Text = body;
        // v8.5: long lines (zh or en) shrink until they fit inside the box instead of being cut off
        var font = _text.GetThemeFont("normal_font");
        string plain = _hint == "" ? _line : _line + "  " + _hint;
        int size = (int)(36 * K);
        while (size > (int)(22 * K) && font.GetMultilineStringSize(plain, HorizontalAlignment.Left, _text.Size.X - 8, size).Y > _text.Size.Y) size -= 2;
        _text.AddThemeFontSizeOverride("normal_font_size", size);
        _text.AddThemeFontSizeOverride("bold_font_size", size);
    }

    /// <summary>Tutorial heading (no story speaker): the name tab shows this text instead.</summary>
    public void SetTitle(string title, string text)
    {
        Set("", text);
        _name.Text = title;
        _name.Visible = title != "";
    }

    public override void _Draw()
    {
        if (_tex == null)
        {
            Art.Fill(this, Art.RoundRect(0, 60 * K, Size.X, Size.Y, 24), new Color(UiKit.Panel, 0.97f), UiKit.Frame, 3);
            return;
        }
        DrawTextureRect(PlayerSpeaking && _texPlayer != null ? _texPlayer : _tex, new Rect2(Vector2.Zero, Size), false);
    }
}
