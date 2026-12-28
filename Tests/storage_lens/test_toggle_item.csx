// parents: @.frostline/graph/m-storage-lens-interaction.xml
#load "../fixtures/storage_lens.csx"
using Scope = Microtools.Features.StorageLens.ActionDispatcher.AllowanceToggleType;

using (var lens = await StorageLensFixture.Build())
{
    lens.Toggle(lens.Steel, Scope.Item);
    Assert.True(lens.Allows(lens.Storage, lens.Steel));
    Assert.False(lens.Allows(lens.Storage, lens.Wood));

    lens.Toggle(lens.Steel, Scope.Item);
    Assert.Empty(lens.Storage.settings.filter.AllowedThingDefs);
    await Flat.Observe();
}
