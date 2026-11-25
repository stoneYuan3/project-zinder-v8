using Godot;
using Zinder.Core;

namespace Zinder.Game;

/// <summary>
/// Staff room (GDD II.I / III.A): Edgar's exam table on the left, Maggie's counter on the right; a locked spot shows an
/// empty workstation. Each station shows name, portrait, level, current and next effect, price, Flesh balance,
/// Upgrade (disabled with the shortfall when funds are short; MAX at level 3). Upgrades check the balance first and
/// save immediately. Mouse is enabled here.
/// </summary>
public partial class StaffRoom : Control
{
    static GameRoot G => GameRoot.I;
    static SaveData Save => G.Save;

    private Control _ui = null!;
    private TaskCompletionSource? _tcs;
    private string? _flash;
    private StaffId _flashFor;

    public bool Open => _tcs != null;
    public Button? DevBack { get; private set; }
    public readonly Dictionary<StaffId, Button> DevUpgrade = new();

    public override void _Ready()
    {
        Size = new Vector2(1920, 1080);
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        AddChild(UiKit.Place(new ColorRect { Color = new Color(0.06f, 0.04f, 0.08f, 0.55f), MouseFilter = MouseFilterEnum.Ignore }, 0, 0, 1920, 1080));
        AddChild(UiKit.Place(new Painter { Paint = PaintRoom }, 0, 0, 1920, 1080));
        _ui = UiKit.Place(new Control { MouseFilter = MouseFilterEnum.Ignore }, 0, 0, 1920, 1080);
        AddChild(_ui);
        G.LanguageChanged += () => { if (Visible) Build(); };
    }

    /// <summary>Shows the room until Back. <paramref name="tutorial"/> plays the first-visit lines.</summary>
    public async Task Show(DialogueOverlay dialogue, bool tutorial)
    {
        Visible = true;
        Build();
        if (tutorial)
        {
            await dialogue.Play("staffroom_tut");
            Save.StaffRoomTutorialDone = true;
            G.Persist();
        }
        _tcs = new TaskCompletionSource();
        await _tcs.Task;
        _tcs = null;
        Visible = false;
    }

    public override void _Input(InputEvent ev)
    {
        if (Visible && _tcs != null && !Modals.AnyOpen && ev is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            GetViewport()?.SetInputAsHandled();
            _tcs.TrySetResult();
        }
    }

    private void Build()
    {
        foreach (Node c in _ui.GetChildren()) c.QueueFree();
        DevUpgrade.Clear();
        var title = UiKit.Label(G.T("staff.title"), 56, UiKit.Gold, HorizontalAlignment.Center, bold: true);
        UiKit.Place(title, 0, 24, 1920, 80);
        _ui.AddChild(title);
        DevBack = UiKit.Button(G.T("staff.back"), () => _tcs?.TrySetResult(), 28, new Vector2(320, 66));
        UiKit.Place(DevBack, 30, 30, 320, 66);
        _ui.AddChild(DevBack);
        var flesh = UiKit.Label(G.F("staff.flesh", Save.Flesh), 36, UiKit.Gold, HorizontalAlignment.Right, bold: true);
        UiKit.Place(flesh, 1380, 30, 500, 66);
        _ui.AddChild(flesh);
        BuildStation(StaffId.Edgar, 60);
        BuildStation(StaffId.Maggie, 990);
    }

    private void BuildStation(StaffId id, float x)
    {
        int lv = Economy.Level(Save, id);
        string key = id == StaffId.Edgar ? "edgar" : "maggie";
        var stationLabel = UiKit.Label(G.T($"staff.station_{key}"), 26, UiKit.InkDim, HorizontalAlignment.Center);
        UiKit.Place(stationLabel, x, 900, 870, 40);
        _ui.AddChild(stationLabel);

        if (lv == 0)
        {
            var locked = UiKit.Wrapped(G.T($"staff.locked_{key}"), 32, UiKit.InkDim, HorizontalAlignment.Center);
            UiKit.Place(locked, x + 80, 400, 710, 200);
            _ui.AddChild(locked);
            return;
        }

        var npc = new NpcView { Framed = true, Npc = key, ShowName = true };
        UiKit.Place(npc, x + 10, 130, 360, 560);
        _ui.AddChild(npc);
        npc.Refresh();

        var panel = new PanelContainer();
        UiKit.Place(panel, x + 380, 130, 490, 0);
        _ui.AddChild(panel);
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 10);
        panel.AddChild(col);
        col.AddChild(UiKit.Label(G.T($"speaker.{key}"), 38, UiKit.Gold, bold: true));
        col.AddChild(Wrap(G.T($"staff.role_{key}"), 22, UiKit.InkDim));
        col.AddChild(UiKit.Label(G.F("staff.level", lv, GameConfig.StaffMaxLevel), 30, UiKit.Ink, bold: true));
        col.AddChild(Wrap(G.F("staff.current", Effect(id, lv)), 24, UiKit.Ink));
        if (lv < GameConfig.StaffMaxLevel)
        {
            int cost = Economy.NextCost(Save, id);
            col.AddChild(Wrap(G.F("staff.next", Effect(id, lv + 1)), 24, UiKit.InkDim));
            col.AddChild(UiKit.Label(G.F("staff.cost", cost), 30, UiKit.Gold, bold: true));
            var btn = UiKit.Button(G.T("staff.upgrade"), () => Upgrade(id), 30, new Vector2(450, 70));
            btn.Disabled = Save.Flesh < cost;
            col.AddChild(btn);
            DevUpgrade[id] = btn;
            if (Save.Flesh < cost) col.AddChild(UiKit.Label(G.F("staff.short", cost - Save.Flesh), 24, UiKit.Bad));
        }
        else col.AddChild(UiKit.Label(G.T("staff.max"), 48, UiKit.Good, HorizontalAlignment.Center, bold: true));
        if (_flash != null && _flashFor == id) col.AddChild(UiKit.Label(_flash, 30, UiKit.Good, HorizontalAlignment.Center, bold: true));
    }

    private static Label Wrap(string text, int size, Color color)
    {
        var l = UiKit.Wrapped(text, size, color);
        l.CustomMinimumSize = new Vector2(440, 0);
        return l;
    }

    public static string Effect(StaffId id, int level) => id == StaffId.Edgar
        ? G.F("effect.edgar", GameConfig.EdgarBonus(level), Math.Max(GameConfig.StreakMin, 10 - GameConfig.EdgarBonus(level)))
        : G.F("effect.maggie", GameConfig.MaggieChargesFor(level));

    private void Upgrade(StaffId id)
    {
        var r = Economy.TryUpgrade(Save, id);   // checks the balance first
        if (r == UpgradeResult.Ok)
        {
            G.Persist();                         // save immediately
            G.Sfx.Play(SfxEvent.Upgrade);
            _flash = G.T("staff.upgraded");
            _flashFor = id;
            GetTree().CreateTimer(1.6).Timeout += () => { _flash = null; if (IsInsideTree() && Visible) Build(); };
        }
        Build();
    }

    private void PaintRoom(Painter p)
    {
        // Placeholder props on the reception background until the staff room has its own art.
        // left: Edgar's exam table + lamp
        Art.Fill(p, Art.Rect(80, 720, 900, 760), new Color(0.7f, 0.74f, 0.78f), new Color(0.2f, 0.2f, 0.25f), 4);
        Art.Fill(p, Art.Rect(110, 760, 140, 890), new Color(0.5f, 0.52f, 0.56f));
        Art.Fill(p, Art.Rect(840, 760, 870, 890), new Color(0.5f, 0.52f, 0.56f));
        // right: Maggie's counter + plates
        Art.Fill(p, Art.Rect(1010, 720, 1860, 890), new Color(0.55f, 0.35f, 0.2f), new Color(0.2f, 0.12f, 0.08f), 4);
        for (int i = 0; i < 3; i++) Art.DrawPlate(p, new Vector2(1700 + i * 18, 700 - i * 6), 34, false);
        Art.DrawFleshIcon(p, new Vector2(1330, 64), 22);
    }
}
