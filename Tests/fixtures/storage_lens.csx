// parents: @.frostline/graph/s-testing.xml
#load "storage.csx"
using Lens = Microtools.Features.StorageLens;

class StorageLensFixture : StorageFixture
{
    public readonly Zone_Stockpile Storage;
    public readonly Lens.State State;
    readonly Lens.ThingsProvider things;
    readonly Lens.AllowanceProvider allowance;
    readonly Lens.ActionDispatcher actions;
    readonly IDisposable session;

    public override void Dispose()
    {
        session.Dispose();
        base.Dispose();
    }

    StorageLensFixture(Flat world) : base(world)
    {
        Storage = Stockpile((6, 6), (7, 6));
        State = new Lens.State { CurrentMap = Map, SelectedStorage = Storage };
        things = new Lens.ThingsProvider(State);
        allowance = new Lens.AllowanceProvider(State);
        actions = new Lens.ActionDispatcher(State);
        session = Microtools.Graphics.ThingRenderTap.Acquire();
    }

    public static async Task<StorageLensFixture> Build()
    {
        var world = await Flat16.Build();
        Find.CameraDriver.JumpToCurrentMapLoc(world.Center);
        var lens = new StorageLensFixture(world);
        try
        {
            await Rwh.WaitFrames(2);
            return lens;
        }
        catch { lens.Dispose(); throw; }
    }

    public void Refresh()
    {
        things.Update();
        allowance.Update();
    }

    public void Toggle(Thing item, Lens.ActionDispatcher.AllowanceToggleType scope)
    {
        // StorageLens.Update refreshes both providers before dispatching each click.
        Refresh();
        Assert.Contains(item, State.StorableForSelectedStorageInView);
        actions.ToggleAllowance(item, scope);
    }

    public bool Allowed(string def) => Storage.settings.filter.Allows(ThingDef.Named(def));
}
