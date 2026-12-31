using System.Linq;
using System.Numerics;
using Content.Client._SW.GlobalWar.UI;
using Content.Shared._SW.Pazaak;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Client._SW.Pazaak;

/// <summary>Presentation only; every card and score comes from the server's private reply.</summary>
public sealed class SWPazaakBoard : Control
{
    private SWPazaakReply? _state;
    private readonly IGameTiming _timing = IoCManager.Resolve<IGameTiming>();
    private readonly TimeSpan[,] _dealt = new TimeSpan[2, 9];

    public void SetState(SWPazaakReply state)
    {
        if (ReferenceEquals(_state, state)) return;
        var oldBoards = _state == null ? null : new[] { _state.OpponentBoard, _state.PlayerBoard };
        var newBoards = new[] { state.OpponentBoard, state.PlayerBoard };
        for (var row = 0; row < 2; row++)
        {
            var old = oldBoards?[row];
            var reset = old == null || newBoards[row].Count < old.Count ||
                        old.Where((value, i) => i >= newBoards[row].Count || newBoards[row][i] != value).Any();
            var firstNew = reset ? 0 : old!.Count;
            for (var i = firstNew; i < Math.Min(9, newBoards[row].Count); i++)
                _dealt[row, i] = _timing.CurTime;
        }
        _state = state;
    }
    private static readonly Color Felt = Color.FromHex("#103C3A");
    private static readonly Color Brass = Color.FromHex("#A88651");
    private static readonly Color DimBrass = Color.FromHex("#534830");
    private static readonly Color Ink = Color.FromHex("#102925");
    private static readonly Color Ivory = Color.FromHex("#F3E8CA");
    private static readonly Color Aqua = Color.FromHex("#7BCFD1");
    private static readonly Color Coral = Color.FromHex("#EA8C7A");
    private static readonly Color Green = Color.FromHex("#87BA8B");
    private static readonly Color Amber = Color.FromHex("#E3B66B");

    public SWPazaakBoard() { MinHeight = 300; MouseFilter = MouseFilterMode.Ignore; }

    protected override void Draw(DrawingHandleScreen h)
    {
        base.Draw(h);
        var s = UIScale;
        var w = PixelWidth / s;
        var height = PixelHeight / s;
        void Rect(float x, float y, float width, float ht, Color color, bool fill = true) =>
            h.DrawRect(UIBox2.FromDimensions(new Vector2(x, y) * s, new Vector2(width, ht) * s), color, fill);
        void Text(string text, float x, float y, Color color, int size = 12) =>
            h.DrawString(SWGlobalWarConsoleStyle.Bold(size), new Vector2(x, y) * s, text, s, color);

        void Line(float x1, float y1, float x2, float y2, Color color) =>
            h.DrawLine(new Vector2(x1, y1) * s, new Vector2(x2, y2) * s, color);
        void Diamond(float x, float y, float radius, Color color, bool filled)
        {
            if (filled)
                for (var k = -(int) radius; k <= (int) radius; k++)
                    Line(x - (radius - Math.Abs(k)), y + k, x + (radius - Math.Abs(k)), y + k, color);
            else
            {
                Line(x, y - radius, x + radius, y, color); Line(x + radius, y, x, y + radius, color);
                Line(x, y + radius, x - radius, y, color); Line(x - radius, y, x, y - radius, color);
            }
        }
        // Layered rim and shaded, stepped felt avoid texture assets and scale with the window.
        Rect(0, 0, w, height, Color.FromHex("#1B1A16"));
        Rect(2, 2, w - 4, height - 4, Color.FromHex("#AD8954"));
        Rect(4, 4, w - 8, height - 8, Color.FromHex("#493C2B"));
        Rect(7, 7, w - 14, height - 14, Color.FromHex("#D0AA6D"), false);
        Rect(10, 10, w - 20, height - 20, Color.FromHex("#082D29"));
        Rect(15, 15, w - 30, height - 30, Color.FromHex("#10443B"));
        Rect(20, 20, w - 40, height - 40, Color.FromHex("#175347"));
        Rect(26, 26, w - 52, height - 52, Color.FromHex("#19584B"));
        Rect(15, 15, w - 30, height - 30, Color.FromHex("#4C7962"), false);
        foreach (var corner in new[] { new Vector2(13,13), new Vector2(w-13,13), new Vector2(13,height-13), new Vector2(w-13,height-13) })
            Diamond(corner.X, corner.Y, 4, Brass, true);
        if (_state == null) return;
        var state = _state;
        var left = 25f;
        var cardW = Math.Min(64, (w - 270) / 9f - 5);
        var cardH = 83f;
        var step = cardW + 5;
        var right = left + 9 * step + 18;
        var names = new[] { state.IsTraining ? Loc.GetString("sw-pazaak-droid") : state.Opponent, state.Player };
        var boards = new[] { state.OpponentBoard, state.PlayerBoard };
        var sides = new[] { state.OpponentSideCards, state.PlayerSideCards };
        var wins = new[] { state.OpponentScore, state.PlayerScore };
        for (var row = 0; row < 2; row++)
        {
            var y = 24 + row * 137;
            var active = state.Phase == SWPazaakPhase.Playing && (row == 1 ? state.IsTurn : !state.IsTurn);
            var name = names[row];
            if (name.Length > 20) name = name[..19] + "…";
            var stopped = row == 1 ? state.PlayerStood : state.OpponentStood;
            var phase = stopped ? Loc.GetString("sw-pazaak-stood") : active ? Loc.GetString("sw-pazaak-active") : "";
            Text(name + "   " + phase, left, y, active ? Amber : Ivory, 14);
            for (var i = 0; i < 9; i++)
            {
                var x = left + i * step;
                var top = y + 23f;
                var mark = Color.FromHex("#5E8B6C");
                // Light corner stencils leave the felt visible between cards.
                foreach (var dx in new[] {0f, cardW - 8})
                foreach (var dy in new[] {0f, cardH - 8})
                {
                    var sx = dx == 0 ? 1 : -1; var sy = dy == 0 ? 1 : -1;
                    var px = x + dx + (dx == 0 ? 0 : 8); var py = top + dy + (dy == 0 ? 0 : 8);
                    Line(px, py, px + sx * 7, py, mark); Line(px, py, px, py + sy * 7, mark);
                }
                if (i >= boards[row].Count) continue;
                var age = (float) (_timing.CurTime - _dealt[row, i]).TotalSeconds;
                var progress = Math.Clamp(age / .28f, 0f, 1f);
                top += (1f - progress) * (1f - progress) * 12f;
                var side = i < sides[row].Count && sides[row][i];
                SWPazaakCardArt.Draw(h, new Vector2(x, top) * s, new Vector2(cardW, cardH), s, boards[row][i], main: !side);
            }
            Rect(right - 9, y + 13, w - right - 16, 97, Color.FromHex(active ? "#594B32" : "#163C34"));
            Rect(right - 7, y + 15, w - right - 20, 93, Color.FromHex("#102E2A"));
            Rect(right - 5, y + 17, w - right - 24, 89, active ? Amber : DimBrass, false);
            Text(Loc.GetString("sw-pazaak-total"), right, y + 23, Ivory, 11);
            Text($"{boards[row].Sum()} / 20", right, y + 43, active ? Amber : Ivory, 20);
            for (var i = 0; i < 3; i++) Diamond(right + 8 + i * 22, y + 88, 6, i < wins[row] ? Amber : Color.FromHex("#71917A"), i < wins[row]);
        }
        Rect(left, 136, right - left - 12, 20, Color.FromHex("#103C34"));
        Line(left, 136, right - 12, 136, Color.FromHex("#628968"));
        Line(left, 156, right - 12, 156, Color.FromHex("#365E4D"));
        var separator = state.Phase == SWPazaakPhase.Playing ? Loc.GetString(state.IsTurn ? "sw-pazaak-your-turn" : "sw-pazaak-wait-turn") : Loc.GetString(state.Phase == SWPazaakPhase.MatchResult ? "sw-pazaak-match-result-short" : "sw-pazaak-set-result-short");
        Text(separator, left + 12, 139, Ivory, 11);
        Text(Loc.GetString("sw-pazaak-opponent-cards", ("count", state.OpponentHandCount)), right, 132, Ivory, 11);
        for (var i = 0; i < Math.Min(4, state.OpponentHandCount); i++)
        {
            var x = right + i * 22;
            Rect(x, 148, 18, 24, Color.FromHex("#142C2A"));
            Rect(x + 2, 150, 14, 20, Brass, false);
            Diamond(x + 9, 160, 4, Amber, false);
        }
    }
}

/// <summary>Countdown remains visible while the rules panel is open.</summary>
public sealed class SWPazaakTimer : Control
{
    private readonly IGameTiming _timing = IoCManager.Resolve<IGameTiming>();
    private SWPazaakReply? _state;
    private TimeSpan _received;

    public SWPazaakTimer() { MinWidth = 100; MinHeight = 24; MouseFilter = MouseFilterMode.Ignore; }
    public void SetState(SWPazaakReply state)
    {
        if (ReferenceEquals(_state, state)) return;
        _state = state;
        _received = _timing.CurTime;
    }
    protected override void Draw(DrawingHandleScreen h)
    {
        base.Draw(h);
        if (_state == null || _state.Phase == SWPazaakPhase.Lobby || _state.RemainingSeconds <= 0) return;
        var seconds = Math.Max(0, _state.RemainingSeconds - (int) (_timing.CurTime - _received).TotalSeconds);
        h.DrawString(SWGlobalWarConsoleStyle.SmallStrong, Vector2.Zero, Loc.GetString("sw-pazaak-timer", ("seconds", seconds)), UIScale, Color.FromHex("#E3B66B"));
    }
}
