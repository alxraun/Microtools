// parents: @.frostline/graph/m-storage-lens-interaction.xml
#load "../fixtures/storage_lens.csx"
using Scope = Microtools.Features.StorageLens.ActionDispatcher.AllowanceToggleType;

using (var lens = await StorageLensFixture.Build())
{
    lens.Toggle(lens.Steel, Scope.All);
    var allowed = lens.Storage.settings.filter.AllowedThingDefs.ToHashSet();
    Assert.Contains(lens.Steel.def, allowed);
    Assert.True(allowed.SetEquals(lens.Storage.GetParentStoreSettings().filter.AllowedThingDefs));

    lens.Toggle(lens.Steel, Scope.All);
    Assert.Empty(lens.Storage.settings.filter.AllowedThingDefs);
    await Flat.Observe();
}
