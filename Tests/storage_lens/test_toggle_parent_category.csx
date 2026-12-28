// parents: @.frostline/graph/m-storage-lens-interaction.xml
#load "../fixtures/storage_lens.csx"
using Scope = Microtools.Features.StorageLens.ActionDispatcher.AllowanceToggleType;

using (var lens = await StorageLensFixture.Build())
{
    var rice = lens.Spawn("RawRice", (8, 9));
    await Rwh.WaitFrames(2);
    lens.Toggle(rice, Scope.ParentCategory);

    Assert.True(lens.Allowed("RawRice"));
    Assert.True(lens.Allowed("RawPotatoes"));
    Assert.True(lens.Allowed("Milk"));
    Assert.False(lens.Allowed("MealSimple"));
}
