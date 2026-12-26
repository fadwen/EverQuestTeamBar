namespace TeamBar;

// The designer is a transaction on one monitor. Paint order is temporary and
// independent of the seat numbers used by assignments, the master and swaps.
internal sealed class GameViewCustomDraft
{
    internal const string Option = "Custom";
    internal const int Limit = 6;
    internal static object[] Capacities => [.. Enumerable.Range(0, Limit + 1).Cast<object>(), Option];
    internal sealed record Seat(Rectangle Bounds, string Character, GameViewWindow? Window, int Original, int Color);
    private sealed record State(Seat[] Seats, int[] Order);
    private State state;
    private readonly Stack<State> undo = [], redo = [];
    private State? dragStart;
    private readonly GameViewCustom? original;
    private readonly GameViewCustom initial;

    internal int Width { get; }
    internal int Height { get; }
    internal Seat[] Seats => state.Seats;
    internal int[] Order => state.Order;
    internal int Selected => Order[^1];
    internal Seat Current => Seats[Selected];
    internal bool CanUndo => undo.Count > 0;
    internal bool CanRedo => redo.Count > 0;
    internal int[] OriginalSeats => Seats.Select(s => s.Original).ToArray();
    internal string[] Characters => Seats.Select(s => s.Character).ToArray();
    internal GameViewWindow?[] Windows => Seats.Select(s => s.Window).ToArray();
    internal GameViewCustom Geometry => new(Width, Height, Seats.Select(s => s.Bounds).ToArray());
    // Reopening a layout on a different monitor can round each scaled edge.
    // Changing only an assignment must not bake that rounding into the file.
    internal GameViewCustom GeometryToSave => original is not null && initial.Equals(Geometry) ? original : Geometry;

    internal GameViewCustomDraft(GameViewScreen screen, Rectangle? area, string[] characters, GameViewWindow?[] windows, int selected)
    {
        Width = area?.Width ?? screen.Custom?.Width ?? 1920;
        Height = area?.Height ?? screen.Custom?.Height ?? 1080;
        var bounds = new Rectangle(0, 0, Width, Height);
        if (Width <= 0 || Height <= 0) throw new InvalidDataException("This screen has no usable area.");
        var seats = screen.Count == 0 ? [new Seat(bounds, "", null, -1, 0)]
            : GameViewGeometry.Slots(screen, bounds).Select((r, i) => new Seat(r, characters[i] ?? "", windows[i], i, i)).ToArray();
        state = new(seats, Enumerable.Range(0, seats.Length).ToArray());
        original = screen.Custom;
        initial = Geometry;
        Select(selected);
    }

    internal void Select(int index)
    {
        if (index < 0 || index >= Seats.Length || index == Selected) return;
        state = state with { Order = [.. Order.Where(i => i != index), index] };
    }

    private void Commit(State previous)
    {
        undo.Push(previous);
        redo.Clear();
    }

    internal void Undo()
    {
        if (dragStart is not null || !undo.TryPop(out var previous)) return;
        redo.Push(state);
        state = previous;
    }

    internal void Redo()
    {
        if (dragStart is not null || !redo.TryPop(out var next)) return;
        undo.Push(state);
        state = next;
    }

    internal void Add(int step)
    {
        if (Seats.Length >= Limit) return;
        int color = Enumerable.Range(0, Limit).First(i => Seats.All(s => s.Color != i));
        int Fit(int n, int min) => Math.Min(n, Math.Max(min, (int)Math.Round(n / 2.8 / step) * step));
        int w = Fit(Width, 320), h = Fit(Height, 240);
        int x = Math.Max(0, (Width - w - step) / step * step);
        int y = Math.Max(0, (Height - h - step) / step * step);
        var positions = new[] { new Point(x, step), new Point(x, y), new Point(step, y),
            new Point(step, step), new Point(x / 2, y / 2) };
        var rect = positions.Select(p => new Rectangle(Math.Min(p.X, Width - w), Math.Min(p.Y, Height - h), w, h))
            .OrderBy(r => Seats.Count(s => s.Bounds == r)).First();
        Commit(state);
        state = new([.. Seats, new Seat(rect, "", null, -1, color)], [.. Order, Seats.Length]);
    }

    internal void Remove()
    {
        if (Seats.Length == 1) return;
        int removed = Selected;
        Commit(state);
        state = new(Seats.Where((_, i) => i != removed).ToArray(),
            Order.Where(i => i != removed).Select(i => i < removed ? i : i - 1).ToArray());
    }

    private void Replace(Seat seat)
    {
        var seats = Seats.ToArray();
        seats[Selected] = seat;
        state = state with { Seats = seats };
    }

    internal void Assign(string character, GameViewWindow? window)
    {
        if (Current.Character == character && Current.Window == window) return;
        Commit(state);
        Replace(Current with { Character = character, Window = window });
    }

    internal void Resize(Rectangle rect, bool finished)
    {
        dragStart ??= state;
        if (Current.Bounds != rect) Replace(Current with { Bounds = rect });
        if (!finished) return;
        if (dragStart.Seats[Selected].Bounds != rect) Commit(dragStart);
        dragStart = null;
    }
}
