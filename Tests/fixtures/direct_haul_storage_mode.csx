// parents: @.frostline/graph/s-testing.xml
#load "storage.csx"
using Mode = Microtools.Features.DirectHaulStorageMode;

class DirectHaulStorageModeFixture : StorageFixture
{
    readonly Mode.State state = new();
    readonly Mode.InputHandler input;

    DirectHaulStorageModeFixture(Flat world) : base(world)
    {
        // CurrentMap has an internal setter normally populated on activation.
        typeof(Mode.State).GetProperty(nameof(Mode.State.CurrentMap)).SetValue(state, Map);
        input = new Mode.InputHandler(state, new Mode.ActionDispatcher(state));
    }

    public static async Task<DirectHaulStorageModeFixture> Build() => new(await Flat16.Build());

    public void Select(params Thing[] items)
    {
        state.SelectedThings.Clear();
        state.SelectedThings.AddRange(items);
    }

    public void Click((int, int) cell) => input.HandleClick(Cell(cell));
    public void Drag((int, int) from, (int, int) to) => input.HandleDrag(Cell(from), Cell(to));
}
