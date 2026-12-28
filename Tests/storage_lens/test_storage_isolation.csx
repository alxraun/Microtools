// parents: @.frostline/graph/m-storage-lens-interaction.xml
#load "../fixtures/storage_lens.csx"
using Scope = Microtools.Features.StorageLens.ActionDispatcher.AllowanceToggleType;

using (var lens = await StorageLensFixture.Build())
{
    var other = lens.Stockpile((9, 6), (10, 6));
    lens.Allow(other, lens.Wood);
    lens.Toggle(lens.Steel, Scope.Item);

    Assert.True(lens.Allows(lens.Storage, lens.Steel));
    Assert.Equal(lens.Wood.def, other.settings.filter.AllowedThingDefs.Single());
    await Flat.Observe();
}
